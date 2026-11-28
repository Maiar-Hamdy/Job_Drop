using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JobDrop.Application.Contracts.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

using AppSignInResult = JobDrop.Application.Contracts.Identity.SignInResult;

namespace JobDrop.Infrastructure.Persistence.Identity;

public sealed class IdentityService : IIdentityService
{
    private readonly UserManager<AppUser> _userManager;
    private readonly SignInManager<AppUser> _signInManager;

    public IdentityService(UserManager<AppUser> userManager, SignInManager<AppUser> signInManager)
    {
        _userManager = userManager;
        _signInManager = signInManager;
    }

    public async Task<UserDto?> FindUserByEmailAsync(string email, CancellationToken ct = default)
    {
        var user = await _userManager.FindByEmailAsync(email);
        return user == null ? null : MapToDto(user);
    }

    public async Task<UserDto?> FindUserByIdAsync(Guid id, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(id.ToString());
        return user == null ? null : MapToDto(user);
    }

    public async Task<UserDto?> FindUserByHandleAsync(string handle, CancellationToken ct = default)
    {
        var user = await _userManager.Users.FirstOrDefaultAsync(u => u.Handle == handle, ct);
        return user == null ? null : MapToDto(user);
    }

    public async Task<Guid> CreateUserAsync(string email, string password, string handle, bool isActive, bool emailConfirmed, CancellationToken ct = default)
    {
        var user = new AppUser { Email = email, UserName = email, Handle = handle, IsActive = isActive, EmailConfirmed = emailConfirmed };
        var result = await _userManager.CreateAsync(user, password);
        if (!result.Succeeded) throw new InvalidOperationException(string.Join(", ", result.Errors.Select(e => e.Description)));
        return user.Id;
    }

    public async Task AddToRoleAsync(Guid userId, string role, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user != null) await _userManager.AddToRoleAsync(user, role);
    }

    public async Task<IReadOnlyList<string>> GetUserRolesAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        return user == null ? Array.Empty<string>() : (await _userManager.GetRolesAsync(user)).ToList();
    }

    public async Task UpdateLastLoginAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user != null)
        {
            user.LastLoginAtUtc = DateTimeOffset.UtcNow;
            await _userManager.UpdateAsync(user);
        }
    }

    public async Task<AppSignInResult> CheckPasswordSignInAsync(string email, string password, bool lockoutOnFailure, CancellationToken ct = default)
    {
        var user = await _userManager.FindByEmailAsync(email);
        if (user == null) return new AppSignInResult(false, false);

        var result = await _signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure);
        return new AppSignInResult(result.Succeeded, result.IsLockedOut);
    }

    // S-05: Token generation and confirmation
    public async Task<string> GenerateEmailConfirmationTokenAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null) throw new InvalidOperationException("User not found");
        return await _userManager.GenerateEmailConfirmationTokenAsync(user);
    }

    public async Task<string> GeneratePasswordResetTokenAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null) throw new InvalidOperationException("User not found");
        return await _userManager.GeneratePasswordResetTokenAsync(user);
    }

    public async Task<bool> ConfirmEmailAsync(Guid userId, string token, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null) return false;
        var result = await _userManager.ConfirmEmailAsync(user, token);
        return result.Succeeded;
    }

    public async Task<bool> ResetPasswordAsync(Guid userId, string token, string newPassword, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user == null) return false;
        var result = await _userManager.ResetPasswordAsync(user, token, newPassword);
        return result.Succeeded;
    }

    private static UserDto MapToDto(AppUser user) => new(
        user.Id,
        user.Email,
        user.Handle,
        user.IsActive,
        user.EmailConfirmed,
        user.TokenVersion
    );
}