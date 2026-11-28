using JobDrop.Domain.Common;
using JobDrop.Application.Common;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Domain.Entities.Drops;
using JobDrop.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace JobDrop.Infrastructure.Workers;

/// <summary>
/// Finds expired, unanswered SLAs, marks the drop ExpiredRefunded, refunds 1 credit
/// to BonusBalance and writes an idempotent DropLedgerEntry (refund:sla:{applicationId}).
/// Bounded batch + single SaveChanges = atomic unit of work per cycle.
/// </summary>
public sealed class SlaExpirationRefundWorker : BackgroundService
{
    private readonly IServiceProvider _services;
    private readonly ILogger<SlaExpirationRefundWorker> _logger;
    private readonly TimeSpan _interval = TimeSpan.FromMinutes(1);
    private const int BatchSize = 50;

    public SlaExpirationRefundWorker(IServiceProvider services, ILogger<SlaExpirationRefundWorker> logger)
    {
        _services = services;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("SlaExpirationRefundWorker is starting.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessExpiredSlasAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (DbUpdateConcurrencyException ex)
            {
                _logger.LogWarning(ex, "Concurrency conflict during SLA refund. Will retry on next cycle.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while processing SLA expirations.");
            }

            try { await Task.Delay(_interval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task ProcessExpiredSlasAsync(CancellationToken ct)
    {
        using var scope = _services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var dateTimeProvider = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();

        var nowUtc = dateTimeProvider.UtcNow;

        // Find pending SLAs that have passed their DueAtUtc
        var expiredSlas = await db.ApplicationSlas
            .Where(s => s.Status == SlaStatus.Pending
                     && s.RespondedAtUtc == null
                     && s.DueAtUtc <= nowUtc)
            .OrderBy(s => s.DueAtUtc)
            .Take(BatchSize)
            .ToListAsync(ct);

        if (expiredSlas.Count == 0) return;

        _logger.LogInformation("Found {Count} expired SLA(s) to evaluate.", expiredSlas.Count);

        foreach (var sla in expiredSlas)
        {
            ct.ThrowIfCancellationRequested();

            var application = await db.Applications
                .FirstOrDefaultAsync(a => a.Id == sla.ApplicationId, ct);

            if (application is null)
            {
                _logger.LogWarning("SLA {SlaId} has no Application {ApplicationId}.", sla.Id, sla.ApplicationId);
                sla.MarkExpired(); // Mark as expired to clear from pending
                continue;
            }

            // Terminal-state guard: only refund if still in a state that can expire
            if (application.Status == DropStatus.Rejected || 
                application.Status == DropStatus.ExpiredRefunded || 
                application.Status == DropStatus.Withdrawn ||
                application.Status == DropStatus.Hired)
            {
                sla.MarkExpired(); // Already handled, just clear SLA
                continue;
            }

            var ledgerKey = $"refund:sla:{application.Id}";

            var alreadyRefunded = await db.DropLedgerEntries
                .AnyAsync(e => e.IdempotencyKey == ledgerKey, ct);

            if (alreadyRefunded)
            {
                sla.MarkExpired();
                continue;
            }

            var wallet = await db.DropWalletBalances
                .FirstOrDefaultAsync(w => w.CandidateProfileId == application.CandidateProfileId, ct);

            if (wallet is null)
            {
                _logger.LogWarning("Wallet missing for candidate {CandidateId}.", application.CandidateProfileId);
                sla.MarkExpired();
                continue;
            }

            // Atomic state transition and refund
            application.Status = DropStatus.ExpiredRefunded;
            application.FinalizedAtUtc = nowUtc;
            sla.MarkExpired();
            
            // Refund to Bonus bucket as per spec
            wallet.RefundCredit(WalletBucket.Bonus);

            db.DropLedgerEntries.Add(new DropLedgerEntry(
                candidateProfileId: application.CandidateProfileId,
                bucket: WalletBucket.Bonus,
                delta: 1,
                reasonCode: "SlaExpiredRefund",
                referenceId: application.Id.ToString(),
                idempotencyKey: ledgerKey));

            _logger.LogInformation("Refunded expired SLA for Application {ApplicationId}.", application.Id);
        }

        // Single SaveChanges for the batch, leveraging xmin concurrency tokens
        await db.SaveChangesAsync(ct);
    }
}

