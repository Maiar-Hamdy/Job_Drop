using JobDrop.Domain.Common;
using JobDrop.Application.Common;
using JobDrop.Application.Contracts.Identity;
using JobDrop.Application.Features.Auth.DTOs;
using JobDrop.Domain.Exceptions;
using MediatR;

namespace JobDrop.Application.Features.Auth.Commands;

public sealed class LoginCommandHandler : IRequestHandler<LoginCommand, AuthResponse>
{
    private readonly IIdentityService _identityService;
    private readonly ITokenService _tokens;
    private readonly IDateTimeProvider _time;

    public LoginCommandHandler(IIdentityService identityService, ITokenService tokens, IDateTimeProvider time)
    {
        _identityService = identityService;
        _tokens = tokens;
        _time = time;
    }

    public async Task<AuthResponse> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var user = await _identityService.FindUserByEmailAsync(request.Email.Trim().ToLowerInvariant(), cancellationToken)
            ?? throw new DomainRuleException("Invalid credentials.", "INVALID_CREDENTIALS");

        if (!user.IsActive)
            throw new DomainRuleException("Account is deactivated.", "ACCOUNT_DEACTIVATED");

        if (!user.EmailConfirmed)
            throw new DomainRuleException("Email is not confirmed.", "EMAIL_NOT_CONFIRMED");

        var signInResult = await _identityService.CheckPasswordSignInAsync(user.Email, request.Password, lockoutOnFailure: true, cancellationToken);

        if (signInResult.IsLockedOut)
            throw new DomainRuleException("Account is locked. Try again later.", "ACCOUNT_LOCKED");

        if (!signInResult.Succeeded)
            throw new DomainRuleException("Invalid credentials.", "INVALID_CREDENTIALS");

        await _identityService.UpdateLastLoginAsync(user.Id, cancellationToken);

        var roles = await _identityService.GetUserRolesAsync(user.Id, cancellationToken);
        var tokens = await _tokens.GenerateTokensAsync(user, roles, request.DeviceInfo, cancellationToken);

        return new AuthResponse(
            tokens.AccessToken,
            tokens.RefreshToken,
            tokens.AccessTokenExpiresAtUtc,
            user.Handle,
            user.Email,
            roles);
    }
}


