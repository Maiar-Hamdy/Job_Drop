using JobDrop.Application.Common;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Application.Features.Candidates.Projections;
using JobDrop.Domain.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace JobDrop.WebApi.Controllers.v1.Candidates;

[ApiController]
[Route("api/v1/candidates")]
public sealed class CandidatesController : ControllerBase
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly CandidateCodeGenerator _codeGenerator;
    private readonly IConfiguration _configuration;

    public CandidatesController(
        IApplicationDbContext context,
        ICurrentUser currentUser,
        CandidateCodeGenerator codeGenerator,
        IConfiguration configuration)
    {
        _context = context;
        _currentUser = currentUser;
        _codeGenerator = codeGenerator;
        _configuration = configuration;
    }

    /// <summary>
    /// Get the blind screening dossier for a candidate (anonymized profile for companies).
    /// Hides PII (name, photo, email, phone) until interview stage.
    /// </summary>
    [HttpGet("{candidateProfileId:guid}/blind-dossier")]
    [Authorize(Roles = "Company,Recruiter")]
    [ProducesResponseType(typeof(BlindScreeningDossierDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetBlindDossier(
        [FromRoute] Guid candidateProfileId,
        CancellationToken cancellationToken)
    {
        // Use UserId as the company context for blind code generation 
        // (since ICurrentUser doesn't expose CompanyId directly, UserId serves as the unique viewer context)
        var viewerContextId = _currentUser.UserId ?? Guid.Empty;
        var blindSalt = _configuration["BlindScreening:Salt"] ?? "default-blind-salt";

        var profile = await _context.CandidateProfiles
            .FirstOrDefaultAsync(p => p.Id == candidateProfileId, cancellationToken);

        if (profile == null)
        {
            return NotFound(new { error = "Candidate profile not found.", code = "NOT_FOUND" });
        }

        var dossier = profile.ToBlindDossier(viewerContextId, _codeGenerator, blindSalt);
        return Ok(dossier);
    }
}
