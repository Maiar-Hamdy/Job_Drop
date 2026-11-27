using JobDrop.Domain.Entities.Candidates;
using JobDrop.Domain.Enums;

namespace JobDrop.Domain.Services;

/// <summary>
/// Projects candidate profile into blind or disclosed dossier
/// based on disclosure stage.
/// Complies with BE-03/BE-17: No partial names or rounded coordinates in blind mode.
/// </summary>
public sealed class BlindDossierProjector
{
    private readonly CandidateCodeGenerator _codeGenerator;

    public BlindDossierProjector(CandidateCodeGenerator codeGenerator)
    {
        _codeGenerator = codeGenerator;
    }

    /// <summary>
    /// Determines disclosure stage based on application status.
    /// </summary>
    public DisclosureStage DetermineStage(ApplicationStatus status)
    {
        return status switch
        {
            // Spec: disclose on InviteToInterview (mapped to InterviewScheduled)
            ApplicationStatus.InterviewScheduled => DisclosureStage.Disclosed,
            ApplicationStatus.OfferExtended => DisclosureStage.Disclosed,
            ApplicationStatus.Hired => DisclosureStage.Disclosed,
            _ => DisclosureStage.Blind
        };
    }

    /// <summary>
    /// Masks candidate name.
    /// BE-03: Completely remove names, do not produce partial names like "Sara A."
    /// </summary>
    public string MaskName(string fullName)
    {
        return "[Anonymous]";
    }

    /// <summary>
    /// Generates privacy-buffered location description.
    /// BE-17: Completely remove location data, do not return rounded coordinates.
    /// </summary>
    public string GetApproximateLocation(double latitude, double longitude)
    {
        // Parameters are kept for interface compatibility, but data is never exposed
        return "[Location Hidden]";
    }
}
