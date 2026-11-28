using JobDrop.Application.Contracts.Persistence;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JobDrop.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace JobDrop.Infrastructure.BackgroundJobs;

/// <summary>
/// Expires unaccepted ReverseDrops past their expiry time and refunds credit to the company pool.
/// Uses atomic updates to prevent race conditions and processes in bounded batches.
/// </summary>
public sealed class ReverseDropExpiryWorker : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<ReverseDropExpiryWorker> _logger;

    public ReverseDropExpiryWorker(IServiceProvider serviceProvider, ILogger<ReverseDropExpiryWorker> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("ReverseDropExpiryWorker started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessExpiredReverseDropsAsync(stoppingToken);
                
                // Wait before next batch (e.g., 5 minutes)
                await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("ReverseDropExpiryWorker is stopping.");
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "ReverseDropExpiryWorker encountered an error.");
                // Wait a bit before retrying on error to prevent tight loops
                await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            }
        }
    }

    private async Task ProcessExpiredReverseDropsAsync(CancellationToken stoppingToken)
    {
        using var scope = _serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var now = DateTimeOffset.UtcNow;

        // Find IDs of expired reverse drops that are still 'Sent'
        var expiredDropIds = await db.ReverseDrops
            .Where(rd => rd.Status == ReverseDropStatus.Sent && rd.ExpiresAtUtc <= now)
            .OrderBy(rd => rd.ExpiresAtUtc)
            .Select(rd => rd.Id)
            .Take(100) // Bounded batch
            .ToListAsync(stoppingToken);

        if (expiredDropIds.Count == 0)
        {
            return;
        }

        _logger.LogInformation("Found {Count} expired ReverseDrops to process.", expiredDropIds.Count);

        foreach (var dropId in expiredDropIds)
        {
            try
            {
                await using var transaction = await db.Database.BeginTransactionAsync(stoppingToken);

                // Atomic update: only update if status is still 'Sent'
                var targetStatus = ReverseDropStatus.ExpiredRefunded;
                var currentStatus = ReverseDropStatus.Sent;

                var rowsAffected = await db.Database.ExecuteSqlInterpolatedAsync(
                    $@"UPDATE ""ReverseDrops"" 
                       SET ""Status"" = {targetStatus}, ""RespondedAtUtc"" = {now} 
                       WHERE ""Id"" = {dropId} AND ""Status"" = {currentStatus}",
                    stoppingToken);

                if (rowsAffected > 0)
                {
                    // Successfully claimed this drop. Now refund the pool.
                    var drop = await db.ReverseDrops
                        .Where(rd => rd.Id == dropId)
                        .Select(rd => new { rd.CompanyId })
                        .FirstOrDefaultAsync(stoppingToken);

                    if (drop != null)
                    {
                        var pool = await db.ReverseDropPools
                            .Where(p => p.CompanyId == drop.CompanyId && p.CycleEndUtc >= now)
                            .OrderByDescending(p => p.CycleStartUtc)
                            .FirstOrDefaultAsync(stoppingToken);

                        if (pool != null)
                        {
                            pool.RefundCredit();
                            await db.SaveChangesAsync(stoppingToken);
                            _logger.LogInformation("Refunded credit to ReverseDropPool for Company {CompanyId} due to expired ReverseDrop {DropId}.", drop.CompanyId, dropId);
                        }
                        else
                        {
                            _logger.LogWarning("No active ReverseDropPool found for Company {CompanyId} to refund expired ReverseDrop {DropId}.", drop.CompanyId, dropId);
                        }
                    }
                }

                await transaction.CommitAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to process expired ReverseDrop {DropId}.", dropId);
                // Continue to next item, don't break the whole batch
            }
        }
    }
}


