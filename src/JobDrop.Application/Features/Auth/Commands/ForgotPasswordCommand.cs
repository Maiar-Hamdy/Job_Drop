using System.Text.Json;
using JobDrop.Application.Contracts.Identity;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Domain.Entities.Observability;
using MediatR;

namespace JobDrop.Application.Features.Auth.Commands;

public sealed record ForgotPasswordCommand(string Email) : IRequest<bool>;

public sealed class ForgotPasswordCommandHandler : IRequestHandler<ForgotPasswordCommand, bool>
{
    private readonly IIdentityService _identityService;
    private readonly IApplicationDbContext _context;

    public ForgotPasswordCommandHandler(IIdentityService identityService, IApplicationDbContext context)
    {
        _identityService = identityService;
        _context = context;
    }

    public async Task<bool> Handle(ForgotPasswordCommand request, CancellationToken cancellationToken)
    {
        // Always return true to prevent email enumeration
        var user = await _identityService.FindUserByEmailAsync(request.Email, cancellationToken);
        if (user == null) return true;

        var token = await _identityService.GeneratePasswordResetTokenAsync(user.Id, cancellationToken);
        
        // Enqueue reset email via Outbox
        var outboxMessage = OutboxMessage.Create(
            eventType: "PasswordResetRequested",
            payloadJson: JsonSerializer.Serialize(new {
                UserId = user.Id,
                Email = request.Email,
                ResetToken = token
            })
        );
        _context.OutboxMessages.Add(outboxMessage);
        await _context.SaveChangesAsync(cancellationToken);

        return true;
    }
}