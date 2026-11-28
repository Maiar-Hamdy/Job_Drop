using JobDrop.Application.Common;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Domain.Entities.Drops;
using JobDrop.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Data;
using JobDrop.Domain.Common;

namespace JobDrop.Infrastructure.BackgroundJobs;

/// <summary>
/// Promotes Queued drops up to per-job/company remaining capacity.
/// Spec compliance: bounded batches, one transaction per item, atomic capacity checks,
/// ApplicationSla creation on delivery, and idempotent refunds on cancellation.
/// </summary>
public sealed class QueueDispatchWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<QueueDispatchWorker> _logger;
    private readonly TimeSpan _interval = TimeSpan.FromSeconds(30);
    private const int BatchSize = 50;

    public QueueDispatchWorker(IServiceScopeFactory scopeFactory, ILogger<QueueDispatchWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("QueueDispatchWorker started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessBatchAsync(stoppingToken);
                await Task.Delay(_interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "QueueDispatchWorker encountered an error. Retrying...");
                await Task.Delay(_interval, stoppingToken);
            }
        }
    }

    private async Task ProcessBatchAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var dateTimeProvider = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();

        var queuedApps = await db.Applications
            .Where(a => a.Status == DropStatus.Queued)
            .OrderBy(a => a.CreatedAtUtc)
            .Take(BatchSize)
            .ToListAsync(ct);

        foreach (var app in queuedApps)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

                // 1. Re-validate Job
                var job = await db.Jobs.FindAsync([app.JobId], cancellationToken: ct);
                if (job == null || job.Status != "Published")
                {
                    await CancelAndRefundAsync(db, app, dateTimeProvider, "Job no longer published", ct);
                    await transaction.CommitAsync(ct);
                    continue;
                }

                // 2. Re-validate Company
                var company = await db.Companies.FindAsync([app.CompanyId], cancellationToken: ct);
                if (company == null || !company.IsActive)
                {
                    await CancelAndRefundAsync(db, app, dateTimeProvider, "Company inactive", ct);
                    await transaction.CommitAsync(ct);
                    continue;
                }

                // 3. Re-validate Candidate
                var candidate = await db.CandidateProfiles.FindAsync([app.CandidateProfileId], cancellationToken: ct);
                if (candidate == null || !candidate.IsActive)
                {
                    await CancelAndRefundAsync(db, app, dateTimeProvider, "Candidate inactive", ct);
                    await transaction.CommitAsync(ct);
                    continue;
                }

                // 4. Atomic capacity check and increment (prevents race conditions)
                var today = DateOnly.FromDateTime(dateTimeProvider.UtcNow.DateTime);
                var intake = await db.JobDailyIntakes
                    .Where(i => i.JobId == app.JobId && i.MarketDate == today)
                    .FirstOrDefaultAsync(ct);

                if (intake == null || intake.DeliveredCount >= job.DailyIntakeCap)
                {
                    // Capacity full, skip this item (will retry next cycle)
                    await transaction.RollbackAsync(ct);
                    continue;
                }

                // Atomic increment
                var rowsAffected = await db.Database.ExecuteSqlInterpolatedAsync(
                    $@"UPDATE ""JobDailyIntakes"" 
                       SET ""DeliveredCount"" = ""DeliveredCount"" + 1 
                       WHERE ""JobId"" = {app.JobId} AND ""MarketDate"" = {today} AND ""DeliveredCount"" < {job.DailyIntakeCap}",
                    ct);

                if (rowsAffected == 0)
                {
                    // Race condition: another worker took the last slot
                    await transaction.RollbackAsync(ct);
                    continue;
                }

                // 5. Promote to Delivered
                app.PromoteToDelivered();
                app.DeliveredAtUtc = dateTimeProvider.UtcNow;

                // 6. Create ApplicationSla row (P0 Gap Fix)
                var sla = new ApplicationSla(app.Id, dateTimeProvider.UtcNow.DateTime, 48);
                db.ApplicationSlas.Add(sla);

                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);

                _logger.LogInformation("Promoted application {AppId} to Delivered and created SLA.", app.Id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to process queued application {AppId}.", app.Id);
                // Continue to next item, do not break the batch
            }
        }
    }

    private async Task CancelAndRefundAsync(
        IApplicationDbContext db,
        JobDrop.Domain.Entities.Drops.Application app,
        IDateTimeProvider dateTimeProvider,
        string reason,
        CancellationToken ct)
    {
        app.Cancel(reason);
        app.FinalizedAtUtc = dateTimeProvider.UtcNow;

        var wallet = await db.DropWalletBalances
            .FirstOrDefaultAsync(w => w.CandidateProfileId == app.CandidateProfileId, ct);

        if (wallet != null)
        {
            wallet.RefundCredit(WalletBucket.Bonus);

            var ledgerKey = $"refund:queue_cancel:{app.Id}";
            var alreadyRefunded = await db.DropLedgerEntries.AnyAsync(e => e.IdempotencyKey == ledgerKey, ct);

            if (!alreadyRefunded)
            {
                db.DropLedgerEntries.Add(new DropLedgerEntry(
                    candidateProfileId: app.CandidateProfileId,
                    bucket: WalletBucket.Bonus,
                    delta: 1,
                    reasonCode: "QueueCancelRefund",
                    referenceId: app.Id.ToString(),
                    idempotencyKey: ledgerKey));
            }
        }

        _logger.LogWarning("Cancelled and refunded queued application {AppId}: {Reason}", app.Id, reason);
    }
}

