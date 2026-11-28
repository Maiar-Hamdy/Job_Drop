using JobDrop.Application.Common;
using JobDrop.Domain.Common;
using AppSignInResult = JobDrop.Application.Contracts.Identity.SignInResult;
using Xunit;
using FluentAssertions;
using JobDrop.Application.Contracts.Identity;
using JobDrop.Application.Features.Auth.Commands;
using JobDrop.Application.Features.Auth.DTOs;
using JobDrop.Infrastructure.Persistence.Identity;
using JobDrop.Domain.Exceptions;
using Microsoft.AspNetCore.Identity;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace JobDrop.Application.UnitTests.Features.Auth.Commands;

public class LoginCommandHandlerTests
{
    private readonly SignInManager<AppUser> _signInManager;
    private readonly UserManager<AppUser> _userManager;
    private readonly ITokenService _tokenService;
    private readonly LoginCommandHandler _handler;

    public LoginCommandHandlerTests()
    {
        var userStore = Substitute.For<IUserStore<AppUser>>();
        _userManager = Substitute.For<UserManager<AppUser>>(
            userStore, null!, null!, null!, null!, null!, null!, null!, null!);
        var contextAccessor = Substitute.For<Microsoft.AspNetCore.Http.IHttpContextAccessor>();
        var userPrincipalFactory = Substitute.For<IUserClaimsPrincipalFactory<AppUser>>();
        _signInManager = Substitute.For<SignInManager<AppUser>>(
            _userManager, contextAccessor, userPrincipalFactory, null!, null!, null!, null!);
        _tokenService = Substitute.For<ITokenService>();
        _handler = new LoginCommandHandler(new MockIdentityService(), _tokenService, new MockDateTimeProvider());
    }

    [Fact]
    public async Task Handle_UserNotFound_ShouldThrowDomainRuleException()
    {
        var command = new LoginCommand("notfound@example.com", "password", null);
        _userManager.FindByEmailAsync(Arg.Any<string>()).Returns((AppUser?)null);

        var act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<DomainRuleException>()
            .WithMessage("*Invalid credentials*");
    }

    [Fact]
    public async Task Handle_InactiveUser_ShouldThrowDomainRuleException()
    {
        var user = new AppUser { Email = "test@example.com", IsActive = false, EmailConfirmed = true };
        var command = new LoginCommand("test@example.com", "password", null);
        _userManager.FindByEmailAsync(Arg.Any<string>()).Returns(user);

        var act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<DomainRuleException>()
            .WithMessage("*deactivated*");
    }

    [Fact]
    public async Task Handle_UnconfirmedEmail_ShouldThrowDomainRuleException()
    {
        var user = new AppUser { Email = "test@example.com", IsActive = true, EmailConfirmed = false };
        var command = new LoginCommand("test@example.com", "password", null);
        _userManager.FindByEmailAsync(Arg.Any<string>()).Returns(user);

        var act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<DomainRuleException>()
            .WithMessage("*not confirmed*");
    }

    private class MockIdentityService : IIdentityService
    {
        public Task<UserDto?> FindUserByEmailAsync(string email, CancellationToken ct = default) => Task.FromResult<UserDto?>(null);
        public Task<UserDto?> FindUserByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult<UserDto?>(null);
        public Task<UserDto?> FindUserByHandleAsync(string handle, CancellationToken ct = default) => Task.FromResult<UserDto?>(null);
        public Task<Guid> CreateUserAsync(string email, string password, string handle, bool isActive, bool emailConfirmed, CancellationToken ct = default) => Task.FromResult(Guid.NewGuid());
        public Task AddToRoleAsync(Guid userId, string role, CancellationToken ct = default) => Task.CompletedTask;
        public Task<IReadOnlyList<string>> GetUserRolesAsync(Guid userId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());
        public Task UpdateLastLoginAsync(Guid userId, CancellationToken ct = default) => Task.CompletedTask;
        public Task<AppSignInResult> CheckPasswordSignInAsync(string email, string password, bool lockoutOnFailure, CancellationToken ct = default) => Task.FromResult(new AppSignInResult(true, false));
                public Task<string> GenerateEmailConfirmationTokenAsync(Guid userId, CancellationToken ct = default) => Task.FromResult("mock-token");
        public Task<string> GeneratePasswordResetTokenAsync(Guid userId, CancellationToken ct = default) => Task.FromResult("mock-token");
        public Task<bool> ConfirmEmailAsync(Guid userId, string token, CancellationToken ct = default) => Task.FromResult(true);
        public Task<bool> ResetPasswordAsync(Guid userId, string token, string newPassword, CancellationToken ct = default) => Task.FromResult(true);
    }

    private class MockDateTimeProvider : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
        public DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);
    }}

