using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JobDrop.Application.Contracts.Identity;
using Microsoft.AspNetCore.Identity;

namespace JobDrop.Infrastructure.Persistence.Identity;

// NOTE: Replace 'AppUser' with your actual Identity User class name if it is different (e.g., ApplicationUser)
public class UserService : IUserService
{
    private readonly UserManager<AppUser> _userManager;

    public UserService(UserManager<AppUser> userManager)
    {
        _userManager = userManager;
    }

    public async Task<UserProfileDto?> GetUserProfileAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null) return null;

        return new UserProfileDto(
            Id: user.Id,
            Handle: user.UserName, // Adjust property name if your User class uses 'Handle'
            Email: user.Email,
            AvatarCode: 0, // Adjust if your User class has this property
            PreferredLanguage: null, // Adjust if your User class has this property
            PreferredTheme: null, // Adjust if your User class has this property
            Currency: null, // Adjust if your User class has this property
            TimeZoneId: null, // Adjust if your User class has this property
            CalendarType: null, // Adjust if your User class has this property
            EmailConfirmed: user.EmailConfirmed
        );
    }
}