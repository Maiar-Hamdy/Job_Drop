using System;
using System.Threading;
using System.Threading.Tasks;
using JobDrop.Domain.Entities.Billing;

namespace JobDrop.Application.Features.Billing.Services;

/// <summary>
/// STUB — Sprint 2 will implement real refund safety logic.
/// Ensures one refund per debit (deterministic key refund:{debitId}).
/// </summary>
public class RefundSafetyService
{
    public Task<bool> HasRefundBeenIssuedAsync(Guid debitLedgerEntryId, CancellationToken ct = default)
    {
        // STUB: Sprint 2 will check RefundLedgerEntry.OriginalDebitId
        return Task.FromResult(false);
    }

    public string BuildDeterministicRefundKey(Guid debitLedgerEntryId)
    {
        return $"refund:{debitLedgerEntryId}";
    }

    /// <summary>
    /// STUB: Creates a refund ledger entry record.
    /// </summary>
    public RefundLedgerEntry CreateRefundEntry(Guid originalDebitId, Guid walletId, decimal amount, string triggerEvent)
    {
        return new RefundLedgerEntry
        {
            OriginalDebitId = originalDebitId,
            WalletId = walletId,
            Amount = amount,
            TriggerEvent = triggerEvent,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
    }
}