using JobDrop.Application.Contracts.Identity;
using JobDrop.Domain.Exceptions;
using MediatR;

namespace JobDrop.Application.Features.Auth.Commands;

public sealed record ResetPasswordCommand(string Email, string Token, string NewPassword) : IRequest<bool>;

public sealed class ResetPasswordCommandHandler : IRequestHandler<ResetPasswordCommand, bool>
{
    private readonly IIdentityService _identityService;

    public ResetPasswordCommandHandler(IIdentityService identityService)
    {
        _identityService = identityService;
    }

    public async Task<bool> Handle(ResetPasswordCommand request, CancellationToken cancellationToken)
    {
        var user = await _identityService.FindUserByEmailAsync(request.Email, cancellationToken)
            ?? throw new DomainRuleException("User not found.", "USER_NOT_FOUND");

        var success = await _identityService.ResetPasswordAsync(user.Id, request.Token, request.NewPassword, cancellationToken);
        if (!success)
        {
            throw new DomainRuleException("Invalid or expired reset token.", "INVALID_TOKEN");
        }

        return true;
    }
}