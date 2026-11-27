using System.Text.Json;
using JobDrop.Application.Common;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Application.Features.Billing.Services;
using JobDrop.Application.Features.RecruiterReview.Commands;
using JobDrop.Domain.Entities.Drops;
using JobDrop.Domain.Entities.Observability;
using JobDrop.Domain.Enums;
using JobDrop.Domain.Exceptions;
using JobDrop.Domain.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace JobDrop.Application.Features.RecruiterReview.Handlers;

public sealed class RejectDropHandler : IRequestHandler<RejectDropCommand, bool>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly IResourceAuthorizer _authorizer;
    private readonly DropWalletPolicy _walletPolicy;
    private readonly RefundSafetyService _refundSafetyService;

    public RejectDropHandler(
        IApplicationDbContext context,
        DropWalletPolicy walletPolicy,
        ICurrentUser currentUser,
        IResourceAuthorizer authorizer,
        RefundSafetyService refundSafetyService)
    {
        _context = context;
        _walletPolicy = walletPolicy;
        _currentUser = currentUser;
        _authorizer = authorizer;
        _refundSafetyService = refundSafetyService;
    }

    public async Task<bool> Handle(RejectDropCommand request, CancellationToken ct)
    {
        var app = await _context.Applications
            .FirstOrDefaultAsync(a => a.Id == request.DropId, ct)
            ?? throw new NotFoundException("Drop not found");

        // S-03: Resource-level authorization (IDOR/BOLA prevention)
        if (!_currentUser.UserId.HasValue || !await _authorizer.CanManageCompanyAsync(_currentUser.UserId.Value, app.CompanyId, _currentUser.Roles, ct))
        {
            throw new NotFoundException("Drop not found");
        }

        // 1. Check application status to prevent duplicate/invalid state transitions
        if (app.Status == DropStatus.Rejected || app.Status == DropStatus.ExpiredRefunded || app.Status == DropStatus.Withdrawn)
        {
            throw new DomainRuleException("Application is already in a terminal state.", "ALREADY_TERMINAL");
        }

        // 2. Find the original debit ledger entry for this application
        var originalDebit = await _context.DropLedgerEntries
            .FirstOrDefaultAsync(e => e.ReferenceId == app.Id.ToString() && e.Delta < 0, ct)
            ?? throw new DomainRuleException("Original debit ledger entry not found.", "ORIGINAL_DEBIT_NOT_FOUND");

        // 3. Prevent duplicate refunds using RefundSafetyService (BE-02)
        if (await _refundSafetyService.HasRefundBeenIssuedAsync(originalDebit.Id, ct))
        {
            // Idempotent: already refunded, return success silently
            return true;
        }

        // 4. Transition application state
        app.RejectWithReason(request.ReasonCode, request.Note);

        // 5. Refund to the ORIGINAL bucket (not unconditionally Bonus)
        var wallet = await _context.DropWalletBalances
            .FirstOrDefaultAsync(w => w.CandidateProfileId == app.CandidateProfileId, ct)
            ?? throw new NotFoundException("Wallet not found");

        _walletPolicy.RefundCredit(wallet, originalDebit.Bucket);

        // 6. Create deterministic refund ledger entry (Idempotency key tied to original debit)
        var refundLedgerKey = $"refund:{originalDebit.Id}";
        var refundLedger = new DropLedgerEntry(
            candidateProfileId: app.CandidateProfileId,
            bucket: originalDebit.Bucket,
            delta: 1,
            reasonCode: $"refund:reject:{app.Id}",
            referenceId: app.Id.ToString(),
            idempotencyKey: refundLedgerKey);
        
        _context.DropLedgerEntries.Add(refundLedger);

        // 7. Record in RefundLedgerEntry for BE-02 atomic guarantee (Unique OriginalDebitId)
        var refundEntry = _refundSafetyService.CreateRefundEntry(
            originalDebitId: originalDebit.Id,
            walletId: wallet.Id,
            amount: 1, // Assuming 1 credit per drop
            triggerEvent: "Rejection");
        
        _context.RefundLedgerEntries.Add(refundEntry);

        // 8. Enqueue Outbox Event for rejection/refund
        var outboxMessage = OutboxMessage.Create(
            eventType: "ApplicationRejected",
            payloadJson: JsonSerializer.Serialize(new { 
                ApplicationId = app.Id, 
                ReasonCode = request.ReasonCode, 
                RefundedBucket = originalDebit.Bucket.ToString() 
            })
        );
        _context.OutboxMessages.Add(outboxMessage);

        // 9. Single atomic SaveChanges
        await _context.SaveChangesAsync(ct);
        return true;
    }
}

