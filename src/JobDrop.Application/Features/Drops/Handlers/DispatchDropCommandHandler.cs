using System.Data;
using System.Text.Json;
using JobDrop.Domain.Common;
using JobDrop.Application.Common;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Application.Features.Billing.Services;
using JobDrop.Application.Features.Drops.Commands;
using JobDrop.Domain.Entities.Billing;
using JobDrop.Domain.Entities.Drops;
using JobDrop.Domain.Entities.Observability;
using JobDrop.Domain.Enums;
using JobDrop.Domain.Exceptions;
using JobDrop.Domain.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace JobDrop.Application.Features.Drops.Handlers;

/// <summary>
/// §3.1: Dispatches a drop atomically with idempotent replay.
/// Relies on PostgreSQL default ReadCommitted isolation + IdempotencyKey unique constraint for safety.
/// </summary>
public sealed class DispatchDropCommandHandler : IRequestHandler<DispatchDropCommand, DispatchDropResult>
{
    private readonly IApplicationDbContext _context;
    private readonly DropWalletPolicy _walletPolicy;
    private readonly IDateTimeProvider _time;
    private readonly RefundSafetyService _refundSafetyService;

    public DispatchDropCommandHandler(
        IApplicationDbContext context, 
        DropWalletPolicy walletPolicy, 
        IDateTimeProvider time,
        RefundSafetyService refundSafetyService)
    {
        _context = context;
        _walletPolicy = walletPolicy;
        _time = time;
        _refundSafetyService = refundSafetyService;
    }

    public async Task<DispatchDropResult> Handle(DispatchDropCommand request, CancellationToken cancellationToken)
    {
        // 1. Fast-path Idempotency Check (Read-only)
        var existingApplication = await _context.Applications
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.IdempotencyKey == request.IdempotencyKey, cancellationToken);

        if (existingApplication != null)
        {
            var originalLedger = await _context.DropLedgerEntries
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.ReferenceId == existingApplication.Id.ToString() && e.Delta < 0, cancellationToken);
            
            return new DispatchDropResult(
                existingApplication.Id,
                originalLedger?.Bucket ?? WalletBucket.Daily,
                existingApplication.DueAtUtc?.DateTime ?? _time.UtcNow.AddHours(48).DateTime,
                existingApplication.BatchRank
            );
        }

        // 2. Start Transaction (PostgreSQL defaults to ReadCommitted, safe with concurrency tokens)
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            // 3. Load Wallet (will be protected by concurrency token / unique constraints on save)
            var wallet = await _context.DropWalletBalances
                .FirstOrDefaultAsync(w => w.CandidateProfileId == request.CandidateProfileId, cancellationToken)
                ?? throw new DomainRuleException("Candidate wallet not found");

            // 4. Validate Job and Daily Intake Capacity
            var job = await _context.Jobs
                .AsNoTracking()
                .FirstOrDefaultAsync(j => j.Id == request.JobId, cancellationToken)
                ?? throw new DomainRuleException("Job not found");

            var today = DateOnly.FromDateTime(_time.UtcNow.UtcDateTime);
            var intake = await _context.JobDailyIntakes
                .FirstOrDefaultAsync(i => i.JobId == request.JobId && i.MarketDate == today, cancellationToken);

            if (intake == null || intake.DeliveredCount >= job.DailyIntakeCap)
            {
                throw new DomainRuleException("Job daily intake capacity exceeded");
            }

            // 5. Consume Credit Atomically (mutates tracked entity, protected by concurrency token on SaveChanges)
            var consumedBucket = _walletPolicy.ConsumeCredit(wallet);

            // 6. Create Entities
            var applicationId = Guid.NewGuid();
            var application = global::JobDrop.Domain.Entities.Drops.Application.Create(
                id: applicationId,
                jobId: request.JobId,
                companyId: job.CompanyId,
                candidateProfileId: request.CandidateProfileId,
                idempotencyKey: request.IdempotencyKey
            );

            application.PromoteToDelivered();
            
            // §3.1/BE-01: Create SLA row immediately upon delivery
            var slaDueAt = _time.UtcNow.AddHours(48); // TODO: Replace with real SlaDeadlineCalculator
            application.DueAtUtc = slaDueAt;
            application.SlaPolicyVersion = "v1";

            var ledgerEntry = new DropLedgerEntry(
                candidateProfileId: request.CandidateProfileId,
                bucket: consumedBucket,
                delta: -1,
                reasonCode: "dispatch_drop",
                referenceId: applicationId.ToString(),
                idempotencyKey: $"dispatch_{request.IdempotencyKey}"
            );

            var snapshot = new ApplicationSnapshot
            {
                ApplicationId = application.Id,
                ResumeDocumentId = null,
                ResumeVersion = 1,
                RedactedResumeKey = null,
                ProfileSnapshotJson = "{}",
                MatchBreakdownJson = "{}",
                MatchScore = 0m,
                ConsentVersion = "1.0",
                SharingProtocolJson = "{}",
                FrozenAtUtc = _time.UtcNow
            };

            var sla = new global::JobDrop.Domain.Entities.Drops.ApplicationSla(
                applicationId: application.Id,
                startedAtUtc: _time.UtcNow.DateTime,
                slaHours: 48
            );

            // 7. Add to Context & Increment Intake
            _context.Applications.Add(application);
            _context.ApplicationSnapshots.Add(snapshot);
            _context.DropLedgerEntries.Add(ledgerEntry);
            _context.ApplicationSlas.Add(sla);
            intake.IncrementDelivered();

            // 8. Single atomic SaveChanges (will throw DbUpdateException on unique constraint violation)
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            // 9. Outbox Event (post-commit for performance)
            var outboxMessage = OutboxMessage.Create(
                eventType: "ApplicationDispatched",
                payloadJson: JsonSerializer.Serialize(new {
                    ApplicationId = application.Id,
                    JobId = request.JobId,
                    ConsumedBucket = consumedBucket.ToString()
                })
            );
            _context.OutboxMessages.Add(outboxMessage);
            await _context.SaveChangesAsync(cancellationToken);

            return new DispatchDropResult(
                ApplicationId: application.Id,
                ConsumedFrom: consumedBucket,
                DueAtUtc: slaDueAt.DateTime,
                BatchRank: 1
            );
        }
        catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("23505") == true || ex.InnerException?.Message.Contains("unique") == true)
        {
            // PostgreSQL unique violation (23505) -> Idempotent replay
            await transaction.RollbackAsync(cancellationToken);
            
            var replayApp = await _context.Applications
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.IdempotencyKey == request.IdempotencyKey, cancellationToken);
                
            if (replayApp != null)
            {
                var replayLedger = await _context.DropLedgerEntries
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e => e.ReferenceId == replayApp.Id.ToString() && e.Delta < 0, cancellationToken);
                    
                return new DispatchDropResult(
                    replayApp.Id,
                    replayLedger?.Bucket ?? WalletBucket.Daily,
                    replayApp.DueAtUtc?.DateTime ?? _time.UtcNow.AddHours(48).DateTime,
                    replayApp.BatchRank
                );
            }
            throw;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
}





