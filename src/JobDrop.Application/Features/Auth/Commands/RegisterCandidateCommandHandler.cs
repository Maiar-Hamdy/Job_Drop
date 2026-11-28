using JobDrop.Application.Common;
using JobDrop.Application.Contracts.Identity;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Application.Features.Auth.DTOs;
using JobDrop.Domain.Entities.Candidates;
using JobDrop.Domain.Entities.Drops;
using JobDrop.Domain.Exceptions;
using MediatR;

namespace JobDrop.Application.Features.Auth.Commands;

public sealed record RegisterCandidateCommand(
    string Email,
    string Password,
    string Handle,
    string FullName,
    string? Headline) : IRequest<AuthResponse>;

public sealed class RegisterCandidateCommandHandler : IRequestHandler<RegisterCandidateCommand, AuthResponse>
{
    private readonly IIdentityService _identityService;
    private readonly ITokenService _tokens;
    private readonly IApplicationDbContext _context;
    private readonly IDateTimeProvider _time;

    public RegisterCandidateCommandHandler(
        IIdentityService identityService,
        ITokenService tokens,
        IApplicationDbContext context,
        IDateTimeProvider time)
    {
        _identityService = identityService;
        _tokens = tokens;
        _context = context;
        _time = time;
    }

    public async Task<AuthResponse> Handle(RegisterCandidateCommand request, CancellationToken cancellationToken)
    {
        var existingUser = await _identityService.FindUserByEmailAsync(request.Email, cancellationToken);
        if (existingUser != null)
        {
            throw new DomainRuleException("Email already registered.", "EMAIL_ALREADY_EXISTS");
        }

        var userId = await _identityService.CreateUserAsync(
            request.Email, 
            request.Password, 
            request.Handle, 
            isActive: true, 
            emailConfirmed: false, 
            cancellationToken);

        await _identityService.AddToRoleAsync(userId, "JobSeeker", cancellationToken);

        var candidateProfile = new CandidateProfile(userId, request.FullName, request.Headline);
        _context.CandidateProfiles.Add(candidateProfile);
        await _context.SaveChangesAsync(cancellationToken);

        var wallet = new DropWalletBalance(candidateProfile.Id, 5);
        _context.DropWalletBalances.Add(wallet);
        await _context.SaveChangesAsync(cancellationToken);

        var roles = await _identityService.GetUserRolesAsync(userId, cancellationToken);
        var userDto = await _identityService.FindUserByIdAsync(userId, cancellationToken) 
            ?? throw new DomainRuleException("User not found after creation.", "USER_NOT_FOUND");
            
        var tokens = await _tokens.GenerateTokensAsync(userDto, roles, null, cancellationToken);

        return new AuthResponse(
            tokens.AccessToken,
            tokens.RefreshToken,
            tokens.AccessTokenExpiresAtUtc,
            userDto.Handle,
            userDto.Email,
            roles);
    }
}
