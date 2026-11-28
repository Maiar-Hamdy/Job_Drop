using JobDrop.Application.Common;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Domain.Entities.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace JobDrop.Application.Features.Messaging.Handlers;

public sealed class SendMessageCommandHandler
    : IRequestHandler<Commands.SendMessageCommand, Commands.SendMessageResult>
{
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IResourceAuthorizer _authorizer;

    public SendMessageCommandHandler(
        IApplicationDbContext db, 
        ICurrentUser currentUser, 
        IResourceAuthorizer authorizer)
    {
        _db = db;
        _currentUser = currentUser;
        _authorizer = authorizer;
    }

    public async Task<Commands.SendMessageResult> Handle(
        Commands.SendMessageCommand request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated || !_currentUser.UserId.HasValue)
            throw new UnauthorizedAccessException("User is not authenticated.");

        var conversation = await _db.Conversations
            .FirstOrDefaultAsync(c => c.Id == request.ConversationId, cancellationToken)
            ?? throw new JobDrop.Domain.Exceptions.NotFoundException("Conversation not found");

        // BE-07: Conversation gating - messaging must not be authorized until acceptance
        if (!conversation.MessagingEnabled)
        {
            throw new JobDrop.Domain.Exceptions.DomainRuleException(
                "Messaging is not yet enabled for this conversation.", 
                "MESSAGING_NOT_ENABLED");
        }

        // Participant + state checks
        bool isCandidate = _currentUser.CandidateProfileId.HasValue && 
                           _currentUser.CandidateProfileId.Value == conversation.CandidateProfileId;
        
        bool isCompanyMember = false;
        if (!isCandidate)
        {
            isCompanyMember = await _authorizer.CanManageCompanyAsync(
                _currentUser.UserId.Value, 
                conversation.CompanyId, 
                _currentUser.Roles, 
                cancellationToken);
        }

        if (!isCandidate && !isCompanyMember)
        {
            throw new JobDrop.Domain.Exceptions.NotFoundException("Conversation not found"); // S-03: Return 404 to prevent enumeration
        }

        var message = new Message
        {
            ConversationId = request.ConversationId,
            SenderUserId = _currentUser.UserId.Value,
            Body = request.Body
        };
        
        if (request.AttachmentId.HasValue)
        {
            message.AttachmentKey = request.AttachmentId.Value.ToString();
        }

        _db.Messages.Add(message);
        conversation.LastMessageAtUtc = DateTimeOffset.UtcNow;

        await _db.SaveChangesAsync(cancellationToken);
        return new Commands.SendMessageResult(message.Id);
    }
}
