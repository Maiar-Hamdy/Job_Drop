using System.Security.Cryptography;
using System.Text;

namespace JobDrop.Application.Services;

/// <summary>
/// BE-04: Generates a stable, deterministic, non-gendered neutral avatar key for a candidate.
/// Uses SHA256 (process-stable) instead of Guid.GetHashCode() which is randomized per process
/// and could throw OverflowException via Math.Abs(int.MinValue).
/// </summary>
public sealed class NeutralAvatarService
{
    private static readonly string[] NeutralAvatars =
    {
        "avatar-neutral-1", "avatar-neutral-2", "avatar-neutral-3",
        "avatar-neutral-4", "avatar-neutral-5", "avatar-neutral-6"
    };

    /// <summary>
    /// Returns a stable avatar key based on the candidate ID.
    /// </summary>
    public string GetNeutralAvatar(Guid candidateId)
    {
        var bytes = Encoding.UTF8.GetBytes(candidateId.ToString("N"));
        var hash = SHA256.HashData(bytes);

        // Mask the sign bit instead of Math.Abs -> never overflows.
        var hashInt = BitConverter.ToInt32(hash, 0) & int.MaxValue;

        return NeutralAvatars[hashInt % NeutralAvatars.Length];
    }

    /// <summary>
    /// Alias kept for callers using the newer naming.
    /// </summary>
    public string GetNeutralAvatarKey(Guid candidateId) => GetNeutralAvatar(candidateId);
}
