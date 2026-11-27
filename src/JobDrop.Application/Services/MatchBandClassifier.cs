using JobDrop.Domain.Enums;

namespace JobDrop.Application.Services;

/// <summary>
/// Centralized match band classification per BE-05.
/// Boundaries: High >= 90, Medium >= 80 and < 90, Low < 80.
/// </summary>
public sealed class MatchBandClassifier
{
    public MatchBand Classify(decimal matchScore)
    {
        if (matchScore >= 90m) return MatchBand.High;
        if (matchScore >= 80m) return MatchBand.Medium;
        return MatchBand.Low;
    }

    public string GetLabel(MatchBand band)
    {
        return band switch
        {
            MatchBand.High => "High",
            MatchBand.Medium => "Medium",
            MatchBand.Low => "Low",
            _ => "Unknown"
        };
    }
}
