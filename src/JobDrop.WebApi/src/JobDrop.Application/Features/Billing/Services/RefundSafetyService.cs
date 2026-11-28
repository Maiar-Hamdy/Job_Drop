using System;
using System.Threading;
using System.Threading.Tasks;

namespace JobDrop.Application.Features.Billing.Services;

/// <summary>
/// STUB — Sprint 2 will implement real refund safety logic.
/// Ensures one refund per debit (deterministic key refund:{debitId}).
/// </summary>
public class RefundSafetyService
{
    public Task<bool> HasBeenRefundedAsync(Guid debitLedgerEntryId, CancellationToken ct = default)
    {
        // STUB: Sprint 2 will check RefundLedgerEntry.OriginalDebitLedgerEntryId
        return Task.FromResult(false);
    }

    public string BuildDeterministicRefundKey(Guid debitLedgerEntryId)
    {
        return $"refund:{debitLedgerEntryId}";
    }
}