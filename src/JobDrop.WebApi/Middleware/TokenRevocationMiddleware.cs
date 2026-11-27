using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace JobDrop.WebApi.Middleware;

/// <summary>
/// Checks if a JWT's JTI (JWT ID) has been revoked (e.g., after logout).
/// Uses an in-memory ConcurrentDictionary for now. Replace with Redis in production.
/// </summary>
public sealed class TokenRevocationMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<TokenRevocationMiddleware> _logger;

    public TokenRevocationMiddleware(RequestDelegate next, ILogger<TokenRevocationMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var jti = context.User.FindFirst("jti")?.Value;
            if (!string.IsNullOrEmpty(jti) && TokenRevocationStore.IsRevoked(jti))
            {
                _logger.LogWarning("Revoked token detected: {Jti}", jti);
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }
        }

        await _next(context);
    }
}

/// <summary>
/// In-memory token revocation store. Replace with Redis in production.
/// </summary>
public static class TokenRevocationStore
{
    private static readonly ConcurrentDictionary<string, DateTimeOffset> _revokedTokens = new();

    public static void Revoke(string jti, DateTimeOffset expiresAt)
    {
        _revokedTokens.TryAdd(jti, expiresAt);
        Cleanup();
    }

    public static bool IsRevoked(string jti)
    {
        if (_revokedTokens.TryGetValue(jti, out var expiresAt))
        {
            if (expiresAt < DateTimeOffset.UtcNow)
            {
                _revokedTokens.TryRemove(jti, out _);
                return false;
            }
            return true;
        }
        return false;
    }

    private static void Cleanup()
    {
        var expired = _revokedTokens.Where(kvp => kvp.Value < DateTimeOffset.UtcNow).Select(kvp => kvp.Key).ToList();
        foreach (var key in expired)
        {
            _revokedTokens.TryRemove(key, out _);
        }
    }
}

public static class TokenRevocationMiddlewareExtensions
{
    public static IApplicationBuilder UseTokenRevocation(this IApplicationBuilder builder)
        => builder.UseMiddleware<TokenRevocationMiddleware>();
}
