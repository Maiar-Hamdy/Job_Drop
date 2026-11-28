using System;
using System.Threading;
using System.Threading.Tasks;

namespace JobDrop.Application.Contracts.Identity;

public sealed record UserProfileDto(
    Guid Id,
    string? Handle,
    string? Email,
    int AvatarCode,
    string? PreferredLanguage,
    string? PreferredTheme,
    string? Currency,
    string? TimeZoneId,
    string? CalendarType,
    bool EmailConfirmed
);

public interface IUserService
{
    Task<UserProfileDto?> GetUserProfileAsync(Guid userId, CancellationToken cancellationToken = default);
}