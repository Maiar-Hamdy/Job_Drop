using JobDrop.Application.Common;
using JobDrop.Application.Contracts.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobDrop.Infrastructure.Authorization;

/// <summary>
/// Resource-level authorization (S-03). Prevents IDOR/BOLA by verifying
/// ownership / assignment before any handler touches a resource.
/// Callers MUST translate 'false' into 404 (not 403) to avoid enumeration.
/// </summary>
public sealed class ResourceAuthorizer : IResourceAuthorizer
{
    private readonly IApplicationDbContext _db;

    public ResourceAuthorizer(IApplicationDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// A recruiter may triage a job only if they hold an active CompanyMember
    /// row for the job's company AND an explicit JobAssignment with CanTriage.
    /// Being in the same company is NOT sufficient (unassigned job => deny).
    /// </summary>
    public async Task<bool> CanTriageJobAsync(Guid userId, Guid jobId, CancellationToken ct = default)
    {
        if (userId == Guid.Empty || jobId == Guid.Empty) return false;

        return await _db.JobAssignments
            .AsNoTracking()
            .AnyAsync(ja =>
                ja.JobId == jobId &&
                ja.CanTriage &&
                _db.CompanyMembers.Any(cm =>
                    cm.Id == ja.CompanyMemberId &&
                    cm.UserId == userId &&
                    cm.IsActive),
                ct);
    }

    /// <summary>
    /// PlatformAdmin manages any company. Otherwise the caller must be an
    /// active member of that company holding a management role.
    /// </summary>
    public async Task<bool> CanManageCompanyAsync(Guid userId, Guid companyId, IEnumerable<string> roles, CancellationToken ct = default)
    {
        if (userId == Guid.Empty || companyId == Guid.Empty) return false;

        if (roles is not null && roles.Contains("PlatformAdmin")) return true;

        var member = await _db.CompanyMembers
            .AsNoTracking()
            .Where(cm => cm.CompanyId == companyId && cm.UserId == userId && cm.IsActive)
            .Select(cm => new { cm.Role })
            .FirstOrDefaultAsync(ct);

        if (member is null) return false;

        // Evaluated in memory: enum -> string is not translatable by Npgsql.
        var roleName = member.Role.ToString();
        return roleName is "Owner" or "Admin" or "CompanyAdmin" or "Manager";
    }

    /// <summary>
    /// A candidate may only touch their own application.
    /// </summary>
    public async Task<bool> OwnsApplicationAsync(Guid candidateProfileId, Guid applicationId, CancellationToken ct = default)
    {
        if (candidateProfileId == Guid.Empty || applicationId == Guid.Empty) return false;

        return await _db.Applications
            .AsNoTracking()
            .AnyAsync(a => a.Id == applicationId && a.CandidateProfileId == candidateProfileId, ct);
    }
}
