namespace JobDrop.Application.Features.Auth.DTOs;

public sealed record RegistrationResponse(
    string Message,
    string Email,
    bool RequiresVerification = true);