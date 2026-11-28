using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace JobDrop.Application.Contracts.Identity;


public interface IIdentityService
{
    Task<UserDto?> FindUserByEmailAsync(string email, CancellationToken ct = default);
    Task<UserDto?> FindUserByIdAsync(Guid id, CancellationToken ct = default);
    Task<UserDto?> FindUserByHandleAsync(string handle, CancellationToken ct = default);
    Task<Guid> CreateUserAsync(string email, string password, string handle, bool isActive, bool emailConfirmed, CancellationToken ct = default);
    Task AddToRoleAsync(Guid userId, string role, CancellationToken ct = default);
    Task<IReadOnlyList<string>> GetUserRolesAsync(Guid userId, CancellationToken ct = default);
    Task UpdateLastLoginAsync(Guid userId, CancellationToken ct = default);
    Task<SignInResult> CheckPasswordSignInAsync(string email, string password, bool lockoutOnFailure, CancellationToken ct = default);
}
