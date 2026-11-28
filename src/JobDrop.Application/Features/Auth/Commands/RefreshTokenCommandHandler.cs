using JobDrop.Application.Contracts.Identity;
using JobDrop.Application.Features.Auth.DTOs;
using JobDrop.Domain.Exceptions;
using MediatR;

namespace JobDrop.Application.Features.Auth.Commands;

public sealed class RefreshTokenCommandHandler : IRequestHandler<RefreshTokenCommand, AuthResponse>
{
    private readonly ITokenService _tokens;
    private readonly IIdentityService _identityService;

    public RefreshTokenCommandHandler(ITokenService tokens, IIdentityService identityService)
    {
        _tokens = tokens;
        _identityService = identityService;
    }

    public async Task<AuthResponse> Handle(RefreshTokenCommand request, CancellationToken cancellationToken)
    {
        var userId = await _tokens.ValidateRefreshTokenAsync(request.RefreshToken, cancellationToken);
        if (!userId.HasValue)
            throw new DomainRuleException("Invalid or expired refresh token.", "INVALID_REFRESH_TOKEN");

        var user = await _identityService.FindUserByIdAsync(userId.Value, cancellationToken)
            ?? throw new NotFoundException("User", userId.Value);

        if (!user.IsActive)
            throw new DomainRuleException("Account is deactivated.", "ACCOUNT_DEACTIVATED");

        await _tokens.RevokeRefreshTokenAsync(request.RefreshToken, cancellationToken);

        var roles = await _identityService.GetUserRolesAsync(user.Id, cancellationToken);
        var newTokens = await _tokens.GenerateTokensAsync(user, roles, request.DeviceInfo, cancellationToken);

        return new AuthResponse(
            newTokens.AccessToken,
            newTokens.RefreshToken,
            newTokens.AccessTokenExpiresAtUtc,
            user.Handle,
            user.Email,
            roles);
    }
}
