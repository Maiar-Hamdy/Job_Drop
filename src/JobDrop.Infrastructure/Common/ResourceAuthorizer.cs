using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JobDrop.Application.Common;
using JobDrop.Domain.Enums;
using JobDrop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace JobDrop.Infrastructure.Common;

/// <summary>
/// Real implementation of resource-level authorization (S-03).
/// Queries the database to verify ownership/assignment.
/// </summary>
public class ResourceAuthorizer : IResourceAuthorizer
{
    private readonly ApplicationDbContext _db;
    private readonly ILogger<ResourceAuthorizer> _logger;

    public ResourceAuthorizer(ApplicationDbContext db, ILogger<ResourceAuthorizer> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<bool> CanTriageJobAsync(Guid userId, Guid jobId, CancellationToken ct = default)
    {
        // Check if user has an active CompanyMember record AND a JobAssignment with CanTriage = true
        var canTriage = await _db.CompanyMembers
            .AsNoTracking()
            .Where(m => m.UserId == userId && m.IsActive)
            .Join(
                _db.JobAssignments.AsNoTracking().Where(a => a.JobId == jobId && a.CanTriage),
                member => member.Id,
                assignment => assignment.CompanyMemberId,
                (member, assignment) => new { member, assignment }
            )
            .AnyAsync(ct);

        if (!canTriage)
        {
            _logger.LogWarning("IDOR Attempt: User {UserId} tried to access Job {JobId} without triage assignment", userId, jobId);
        }

        return canTriage;
    }

    public async Task<bool> CanManageCompanyAsync(Guid userId, Guid companyId, IEnumerable<string> allowedRoles, CancellationToken ct = default)
    {
        // Parse string roles to enum
        var parsedRoles = allowedRoles
            .Select(r => Enum.TryParse<CompanyMemberRole>(r, ignoreCase: true, out var role) ? role : (CompanyMemberRole?)null)
            .Where(r => r.HasValue)
            .Select(r => r!.Value)
            .ToList();

        if (!parsedRoles.Any())
        {
            _logger.LogWarning("CanManageCompanyAsync called with no valid roles for User {UserId}, Company {CompanyId}", userId, companyId);
            return false;
        }

        // Check if user is an active CompanyMember with an allowed role
        var isMember = await _db.CompanyMembers
            .AsNoTracking()
            .AnyAsync(m => m.UserId == userId 
                        && m.CompanyId == companyId 
                        && m.IsActive 
                        && parsedRoles.Contains(m.Role), ct);

        if (!isMember)
        {
            _logger.LogWarning("IDOR Attempt: User {UserId} tried to manage Company {CompanyId} without proper role", userId, companyId);
        }

        return isMember;
    }

    public async Task<bool> OwnsApplicationAsync(Guid candidateProfileId, Guid applicationId, CancellationToken ct = default)
    {
        // Check if the application belongs to the candidate's profile
        var isOwner = await _db.Applications
            .AsNoTracking()
            .AnyAsync(a => a.Id == applicationId && a.CandidateProfileId == candidateProfileId, ct);

        if (!isOwner)
        {
            _logger.LogWarning("IDOR Attempt: CandidateProfile {ProfileId} tried to access Application {ApplicationId} they do not own", candidateProfileId, applicationId);
        }

        return isOwner;
    }
}