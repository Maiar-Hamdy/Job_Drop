using JobDrop.Application.Common;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Domain.Entities.Messaging;
using JobDrop.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace JobDrop.Application.Features.Messaging.Handlers;

public sealed class ProposeInterviewCommandHandler
    : IRequestHandler<Commands.ProposeInterviewCommand, Guid>
{
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IResourceAuthorizer _authorizer;

    public ProposeInterviewCommandHandler(
        IApplicationDbContext db, 
        ICurrentUser currentUser, 
        IResourceAuthorizer authorizer)
    {
        _db = db;
        _currentUser = currentUser;
        _authorizer = authorizer;
    }

    public async Task<Guid> Handle(
        Commands.ProposeInterviewCommand request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated || !_currentUser.UserId.HasValue)
            throw new UnauthorizedAccessException("User is not authenticated.");

        var conversation = await _db.Conversations
            .FirstOrDefaultAsync(c => c.Id == request.ConversationId, cancellationToken)
            ?? throw new JobDrop.Domain.Exceptions.NotFoundException("Conversation not found");

        // BE-08: Only company members can propose interviews
        bool isCompanyMember = await _authorizer.CanManageCompanyAsync(
            _currentUser.UserId.Value, 
            conversation.CompanyId, 
            _currentUser.Roles, 
            cancellationToken);

        if (!isCompanyMember)
        {
            throw new JobDrop.Domain.Exceptions.NotFoundException("Conversation not found"); // S-03: Return 404 to prevent enumeration
        }

        var proposal = new InterviewProposal
        {
            ConversationId = request.ConversationId,
            ProposedByUserId = _currentUser.UserId.Value,
            CallType = Enum.TryParse<CallType>(request.CallType, true, out var callType)
                ? callType
                : CallType.Voice,
            SlotsJson = System.Text.Json.JsonSerializer.Serialize(request.Slots)
        };

        _db.InterviewProposals.Add(proposal);
        await _db.SaveChangesAsync(cancellationToken);

        return proposal.Id;
    }
}
