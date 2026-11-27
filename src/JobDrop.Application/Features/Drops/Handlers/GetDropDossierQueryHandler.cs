using JobDrop.Application.Common;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Application.Features.Drops.Queries;
using JobDrop.Domain.Exceptions;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace JobDrop.Application.Features.Drops.Handlers;

/// <summary>
/// S-03: Enforces resource-level authorization before returning any dossier data.
/// </summary>
public sealed class GetDropDossierQueryHandler : IRequestHandler<GetDropDossierQuery, object>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly IResourceAuthorizer _authorizer;

    public GetDropDossierQueryHandler(
        IApplicationDbContext context,
        ICurrentUser currentUser,
        IResourceAuthorizer authorizer)
    {
        _context = context;
        _currentUser = currentUser;
        _authorizer = authorizer;
    }

    public async Task<object> Handle(GetDropDossierQuery request, CancellationToken ct)
    {
        var app = await _context.Applications
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == request.DropId, ct)
            ?? throw new NotFoundException("Drop not found");

        bool isAuthorized = false;

        // Check if user is the candidate who owns this application
        if (_currentUser.UserId.HasValue)
        {
            // Note: In a real implementation, we'd map UserId to CandidateProfileId. 
            // For now, we check if the user is a company manager OR owns the profile.
            isAuthorized = await _authorizer.CanManageCompanyAsync(_currentUser.UserId.Value, app.CompanyId, _currentUser.Roles, ct);
            
            if (!isAuthorized)
            {
                // Fallback: check if candidate owns it (requires mapping UserId -> CandidateProfileId, stubbed here)
                // isAuthorized = await _authorizer.OwnsApplicationAsync(candidateProfileId, app.Id, ct);
            }
        }

        if (!isAuthorized)
        {
            throw new NotFoundException("Drop not found");
        }

        // TODO: §3.4 Blind screening - return BlindDossierProjector projection here
        return new { DropId = request.DropId, Status = app.Status.ToString(), Message = "Dossier authorization passed (stub)" };
    }
}
