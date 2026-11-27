using MediatR;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Application.Features.Drops.Commands;
using JobDrop.Domain.Entities.Drops;
using JobDrop.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace JobDrop.Application.Features.Drops.Commands;

public sealed class DispatchDropHandler : IRequestHandler<DispatchDropCommand, DispatchDropResult>
{
    private readonly IApplicationDbContext _context;

    public DispatchDropHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<DispatchDropResult> Handle(DispatchDropCommand request, CancellationToken cancellationToken)
    {
        // 1. Fetch Wallet, Job, and CandidateProfile concurrently
        var wallet = await _context.DropWalletBalances
            .FirstOrDefaultAsync(x => x.CandidateProfileId == request.CandidateProfileId, cancellationToken)
            ?? throw new NotFoundException("Wallet not found for candidate.");

        var job = await _context.Jobs
            .FirstOrDefaultAsync(x => x.Id == request.JobId, cancellationToken)
            ?? throw new NotFoundException("Job not found.");

        var candidateProfile = await _context.CandidateProfiles
            .FirstOrDefaultAsync(x => x.Id == request.CandidateProfileId, cancellationToken)
            ?? throw new NotFoundException("Candidate profile not found.");

        // 2. Eligibility Gates (§3.1)
        if (!candidateProfile.IsActive)
        {
            throw new DomainRuleException("Candidate profile is not active.", "CANDIDATE_INACTIVE");
        }

        if (!job.IsActive || job.Status != "Published")
        {
            throw new DomainRuleException("Job is not active or not published.", "JOB_NOT_AVAILABLE");
        }

        // 3. Explicit Atomic Transaction (§3.1)
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            // 4. Idempotency Check (Fast-fail before domain logic)
            var existingLedger = await _context.DropLedgerEntries
                .FirstOrDefaultAsync(x => x.IdempotencyKey == request.IdempotencyKey, cancellationToken);

            if (existingLedger != null)
            {
                // Idempotent return: the drop was already successfully dispatched with this key
                var appId = Guid.Parse(existingLedger.ReferenceId ?? Guid.Empty.ToString());
                return new DispatchDropResult(appId, existingLedger.Bucket, DateTime.UtcNow, job.CurrentApplicantsCount);
            }

            // 5. Domain Rules: Intake Cap & Wallet Consumption
            if (!job.TryIncrementIntake())
            {
                throw new DomainRuleException("Job has reached its daily intake capacity.", "INTAKE_CAP_REACHED");
            }

            if (!wallet.TryConsumeCredit(out var consumedFrom))
            {
                // Rollback in-memory domain state before throwing
                job.DecrementIntake();
                throw new DomainRuleException("Insufficient Drop credits.", "INSUFFICIENT_BALANCE");
            }

            // 6. Create Application & SLA
            var applicationId = Guid.NewGuid();
            var now = DateTime.UtcNow;
            var sla = new ApplicationSla(applicationId, now, 48); // 48 hours SLA

            // 7. Create Ledger Entry
            var ledgerEntry = new DropLedgerEntry(
                request.CandidateProfileId,
                consumedFrom,
                -1,
                "DROP_DISPATCH",
                applicationId.ToString(),
                request.IdempotencyKey);

            _context.DropWalletBalances.Update(wallet);
            _context.Jobs.Update(job);
            _context.ApplicationSlas.Add(sla);
            _context.DropLedgerEntries.Add(ledgerEntry);

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new DispatchDropResult(applicationId, consumedFrom, sla.DueAtUtc, job.CurrentApplicantsCount);
        }
        catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("23505") == true || ex.InnerException?.Message.Contains("unique constraint") == true)
        {
            // PostgreSQL unique violation on IdempotencyKey (Race condition fallback)
            await transaction.RollbackAsync(cancellationToken);
            throw new DomainRuleException("Drop already dispatched with this idempotency key.", "IDEMPOTENCY_CONFLICT");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
}
