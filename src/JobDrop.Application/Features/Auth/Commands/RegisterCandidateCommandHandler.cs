using System.Text.Json;
using JobDrop.Domain.Common;
using JobDrop.Application.Common;
using JobDrop.Application.Contracts.Identity;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Application.Features.Auth.DTOs;
using JobDrop.Domain.Entities.Candidates;
using JobDrop.Domain.Entities.Drops;
using JobDrop.Domain.Entities.Observability;
using JobDrop.Domain.Exceptions;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace JobDrop.Application.Features.Auth.Commands;

public sealed record RegisterCandidateCommand(
    string Email,
    string Password,
    string Handle,
    string FullName,
    string? Headline) : IRequest<RegistrationResponse>;

public sealed class RegisterCandidateCommandHandler : IRequestHandler<RegisterCandidateCommand, RegistrationResponse>
{
    private readonly IIdentityService _identityService;
    private readonly IApplicationDbContext _context;
    private readonly IDateTimeProvider _time;

    public RegisterCandidateCommandHandler(
        IIdentityService identityService,
        IApplicationDbContext context,
        IDateTimeProvider time)
    {
        _identityService = identityService;
        _context = context;
        _time = time;
    }

    public async Task<RegistrationResponse> Handle(RegisterCandidateCommand request, CancellationToken cancellationToken)
    {
        // 1. Check email uniqueness
        var existingUserByEmail = await _identityService.FindUserByEmailAsync(request.Email, cancellationToken);
        if (existingUserByEmail != null)
        {
            throw new DomainRuleException("Email already registered.", "EMAIL_ALREADY_EXISTS");
        }

        // 2. Check handle uniqueness (S-05 fix)
        var existingUserByHandle = await _identityService.FindUserByHandleAsync(request.Handle, cancellationToken);
        if (existingUserByHandle != null)
        {
            throw new DomainRuleException("Handle already taken.", "HANDLE_ALREADY_TAKEN");
        }

        // 3. Start transaction (S-05 fix: atomic user + profile + wallet)
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            // 4. Create user (emailConfirmed = false, so no tokens can be issued)
            var userId = await _identityService.CreateUserAsync(
                request.Email,
                request.Password,
                request.Handle,
                isActive: true,
                emailConfirmed: false,
                cancellationToken);

            await _identityService.AddToRoleAsync(userId, "JobSeeker", cancellationToken);

            // 5. Create candidate profile
            var candidateProfile = new CandidateProfile(userId, request.FullName, request.Headline);
            _context.CandidateProfiles.Add(candidateProfile);

            // 6. Create wallet (atomic with profile)
            var wallet = new DropWalletBalance(candidateProfile.Id, 5);
            _context.DropWalletBalances.Add(wallet);

            // 7. Single SaveChanges for profile + wallet
            await _context.SaveChangesAsync(cancellationToken);

            // 8. Enqueue verification email via Outbox (S-05 fix: no tokens issued)
            var verificationToken = await _identityService.GenerateEmailConfirmationTokenAsync(userId, cancellationToken);
            var outboxMessage = OutboxMessage.Create(
                eventType: "UserRegistered",
                payloadJson: JsonSerializer.Serialize(new {
                    UserId = userId,
                    Email = request.Email,
                    VerificationToken = verificationToken
                })
            );
            _context.OutboxMessages.Add(outboxMessage);

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            // 9. Return response (no tokens, verification required)
            return new RegistrationResponse(
                Message: "Registration successful. Please check your email to verify your account.",
                Email: request.Email,
                RequiresVerification: true);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
}

