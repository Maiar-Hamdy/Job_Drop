using JobDrop.Application.Contracts.Identity;
using JobDrop.Domain.Exceptions;
using MediatR;

namespace JobDrop.Application.Features.Auth.Commands;

public sealed record VerifyEmailCommand(string Email, string Token) : IRequest<bool>;

public sealed class VerifyEmailCommandHandler : IRequestHandler<VerifyEmailCommand, bool>
{
    private readonly IIdentityService _identityService;

    public VerifyEmailCommandHandler(IIdentityService identityService)
    {
        _identityService = identityService;
    }

    public async Task<bool> Handle(VerifyEmailCommand request, CancellationToken cancellationToken)
    {
        var user = await _identityService.FindUserByEmailAsync(request.Email, cancellationToken)
            ?? throw new DomainRuleException("User not found.", "USER_NOT_FOUND");

        var success = await _identityService.ConfirmEmailAsync(user.Id, request.Token, cancellationToken);
        if (!success)
        {
            throw new DomainRuleException("Invalid or expired verification token.", "INVALID_TOKEN");
        }

        return true;
    }
}