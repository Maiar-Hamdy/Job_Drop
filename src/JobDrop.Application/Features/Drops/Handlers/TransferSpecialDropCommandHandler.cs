using JobDrop.Application.Contracts.Identity;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Domain.Entities.Drops;
using JobDrop.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace JobDrop.Application.Features.Drops.Handlers;

public sealed class TransferSpecialDropCommandHandler
    : IRequestHandler<Commands.TransferSpecialDropCommand, bool>
{
    private readonly IApplicationDbContext _db;
    private readonly IIdentityService _identityService;

    public TransferSpecialDropCommandHandler(IApplicationDbContext db, IIdentityService identityService)
    {
        _db = db;
        _identityService = identityService;
    }

    public async Task<bool> Handle(
        Commands.TransferSpecialDropCommand request,
        CancellationToken cancellationToken)
    {
        var senderId = Guid.Empty; // TODO: From ICurrentUser

        var recipientUser = await _identityService.FindUserByHandleAsync(request.RecipientHandle, cancellationToken)
            ?? throw new InvalidOperationException($"User @{request.RecipientHandle} not found");

        var recipient = await _db.CandidateProfiles
            .FirstOrDefaultAsync(c => c.UserId == recipientUser.Id, cancellationToken)
            ?? throw new InvalidOperationException("Recipient has no candidate profile");

        var senderWallet = await _db.DropWalletBalances
            .FirstOrDefaultAsync(w => w.CandidateProfileId == senderId, cancellationToken)
            ?? throw new InvalidOperationException("Sender wallet not found");

        if (senderWallet.SpecialBalance < request.Amount)
        {
            throw new InvalidOperationException("Insufficient Special balance");
        }

        senderWallet.DebitSpecial(request.Amount);

        var recipientWallet = await _db.DropWalletBalances
            .FirstOrDefaultAsync(w => w.CandidateProfileId == recipient.Id, cancellationToken);

        if (recipientWallet == null)
        {
            recipientWallet = new DropWalletBalance(recipient.Id, dailyLimit: 5);
            _db.DropWalletBalances.Add(recipientWallet);
        }

        recipientWallet.CreditSpecial(request.Amount);

        var senderLedger = new DropLedgerEntry(
            candidateProfileId: senderId,
            bucket: WalletBucket.Special,
            delta: -request.Amount,
            reasonCode: "TransferOut",
            referenceId: recipient.Id.ToString(),
            idempotencyKey: $"transfer:out:{Guid.NewGuid()}");

        var recipientLedger = new DropLedgerEntry(
            candidateProfileId: recipient.Id,
            bucket: WalletBucket.Special,
            delta: request.Amount,
            reasonCode: "TransferIn",
            referenceId: senderId.ToString(),
            idempotencyKey: $"transfer:in:{Guid.NewGuid()}");

        _db.DropLedgerEntries.AddRange(senderLedger, recipientLedger);
        await _db.SaveChangesAsync(cancellationToken);

        return true;
    }
}
