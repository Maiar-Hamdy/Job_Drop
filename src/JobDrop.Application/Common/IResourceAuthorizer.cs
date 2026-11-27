namespace JobDrop.Application.Common;

public interface IResourceAuthorizer
{
    Task<bool> CanTriageJobAsync(Guid userId, Guid jobId, CancellationToken ct = default);
    Task<bool> CanManageCompanyAsync(Guid userId, Guid companyId, IEnumerable<string> roles, CancellationToken ct = default);
    Task<bool> OwnsApplicationAsync(Guid candidateProfileId, Guid applicationId, CancellationToken ct = default);
}
