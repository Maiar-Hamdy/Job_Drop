using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace JobDrop.Application.Common;

/// <summary>
/// Resource-level authorization to prevent IDOR/BOLA attacks (S-03).
/// Returns false for resources outside the caller's tenant to avoid enumeration.
/// Handlers should throw NotFoundException when this returns false.
/// </summary>
public interface IResourceAuthorizer
{
    /// <summary>
    /// Checks if the user is assigned to triage/manage the specified job.
    /// </summary>
    Task<bool> CanTriageJobAsync(Guid userId, Guid jobId, CancellationToken ct = default);

    /// <summary>
    /// Checks if the user is an active member of the company with one of the allowed roles.
    /// </summary>
    Task<bool> CanManageCompanyAsync(Guid userId, Guid companyId, IEnumerable<string> allowedRoles, CancellationToken ct = default);

    /// <summary>
    /// Checks if the application belongs to the specified candidate profile.
    /// </summary>
    Task<bool> OwnsApplicationAsync(Guid candidateProfileId, Guid applicationId, CancellationToken ct = default);
}