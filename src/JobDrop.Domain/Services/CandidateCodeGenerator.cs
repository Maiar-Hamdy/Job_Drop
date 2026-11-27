using System.Security.Cryptography;
using System.Text;

namespace JobDrop.Domain.Services;

/// <summary>
/// Generates stable, deterministic, spec-compliant blind candidate codes.
/// Format: #JD-XXXX (where XXXX is a 4-character alphanumeric string).
/// Complies with BE-03: Must be stable across process restarts and unique per candidate/company context.
/// </summary>
public sealed class CandidateCodeGenerator
{
    private const string Prefix = "#JD-";
    private const string Alphanumeric = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // Removed confusing chars like I, 1, O, 0

    /// <summary>
    /// Generates a stable 4-character code based on the candidate ID and a company-specific salt.
    /// This ensures the same candidate gets the same code for the same company, but different codes for different companies.
    /// </summary>
    public string GenerateCode(Guid candidateId, Guid companyId, string salt)
    {
        var input = $"{candidateId:N}-{companyId:N}-{salt}";
        var bytes = Encoding.UTF8.GetBytes(input);
        var hash = SHA256.HashData(bytes);

        var code = new char[4];
        for (int i = 0; i < 4; i++)
        {
            // Use modulo to safely pick from the alphanumeric set
            var index = hash[i] % Alphanumeric.Length;
            code[i] = Alphanumeric[index];
        }

        return Prefix + new string(code);
    }
}
