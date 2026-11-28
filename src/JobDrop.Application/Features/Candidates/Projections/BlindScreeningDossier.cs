using JobDrop.Domain.Entities.Candidates;
using JobDrop.Domain.Services;

namespace JobDrop.Application.Features.Candidates.Projections;

public sealed record BlindScreeningDossierDto(
    Guid CandidateProfileId,
    string AnonymizedId,
    string? Summary,
    List<string> Skills,
    List<string> Languages,
    List<WorkExperienceDto> WorkExperiences,
    List<EducationDto> Educations);

public sealed record WorkExperienceDto(string Title, string Company, int DurationMonths);
public sealed record EducationDto(string Degree, string Institution);

public static class CandidateProfileBlindExtensions
{
    /// <summary>
    /// Projects a candidate profile into a blind dossier.
    /// BE-03: Uses stable #JD-XXXX format, never exposes real names.
    /// </summary>
    public static BlindScreeningDossierDto ToBlindDossier(
        this CandidateProfile profile,
        Guid companyId,
        CandidateCodeGenerator codeGenerator,
        string blindSalt)
    {
        var anonymizedId = codeGenerator.GenerateCode(profile.Id, companyId, blindSalt);

        return new BlindScreeningDossierDto(
            CandidateProfileId: profile.Id,
            AnonymizedId: anonymizedId,
            Summary: profile.Summary,
            Skills: new List<string>(), // TODO: Map from profile.Skills when available
            Languages: new List<string>(), // TODO: Map from profile.Languages when available
            WorkExperiences: new List<WorkExperienceDto>(), // TODO: Map from profile.WorkExperiences
            Educations: new List<EducationDto>() // TODO: Map from profile.Educations
        );
    }
}
