namespace JobDrop.Application.Contracts.Identity;

public sealed record UserDto(
    Guid Id,
    string? Email,
    string Handle,
    bool IsActive,
    bool EmailConfirmed,
    int TokenVersion = 1
);

public sealed record AuthTokens(string AccessToken, string RefreshToken, DateTimeOffset AccessTokenExpiresAtUtc);

public sealed record SignInResult(bool Succeeded, bool IsLockedOut);

public interface ITokenService
{
    Task<AuthTokens> GenerateTokensAsync(UserDto user, IEnumerable<string> roles, string? deviceInfo, CancellationToken cancellationToken = default);
    Task<Guid?> ValidateRefreshTokenAsync(string refreshToken, CancellationToken cancellationToken = default);
    Task RevokeRefreshTokenAsync(string refreshToken, CancellationToken cancellationToken = default);
    Task RevokeAllUserSessionsAsync(Guid userId, CancellationToken cancellationToken = default);
}