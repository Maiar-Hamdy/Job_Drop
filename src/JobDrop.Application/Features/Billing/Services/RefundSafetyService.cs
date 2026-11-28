using JobDrop.Application.Common;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Domain.Entities.Billing;
using Microsoft.EntityFrameworkCore;

namespace JobDrop.Application.Features.Billing.Services;

/// <summary>
/// BE-02: Ensures at most one refund per debit across rejection, expiration, cancellation, and retries.
/// Enforces atomicity via database constraints and transactional state changes.
/// </summary>
public class RefundSafetyService
{
    private readonly IApplicationDbContext _context;
    private readonly IDateTimeProvider _time;

    public RefundSafetyService(IApplicationDbContext context, IDateTimeProvider time)
    {
        _context = context;
        _time = time;
    }

    /// <summary>
    /// Checks if a refund has already been issued for a specific debit.
    /// </summary>
    public async Task<bool> HasRefundBeenIssuedAsync(Guid originalDebitId, CancellationToken cancellationToken = default)
    {
        return await _context.RefundLedgerEntries
            .AnyAsync(r => r.OriginalDebitId == originalDebitId, cancellationToken);
    }

    /// <summary>
    /// Creates a RefundLedgerEntry to be added to the context. 
    /// Caller is responsible for calling SaveChangesAsync within the same transaction.
    /// </summary>
    public RefundLedgerEntry CreateRefundEntry(
        Guid originalDebitId,
        Guid walletId,
        decimal amount,
        string triggerEvent)
    {
        return new RefundLedgerEntry
        {
            Id = Guid.NewGuid(),
            OriginalDebitId = originalDebitId,
            WalletId = walletId,
            Amount = amount,
            Reason = $"Refund due to {triggerEvent}",
            TriggerEvent = triggerEvent,
            CreatedAtUtc = _time.UtcNow,
            IsProcessed = true
        };
    }
}



