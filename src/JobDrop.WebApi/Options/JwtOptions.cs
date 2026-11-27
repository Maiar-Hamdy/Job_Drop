using System.ComponentModel.DataAnnotations;

namespace JobDrop.WebApi.Options;

public sealed class JwtOptions
{
    [Required(ErrorMessage = "Jwt:Issuer is required")]
    public string Issuer { get; set; } = string.Empty;

    [Required(ErrorMessage = "Jwt:Audience is required")]
    public string Audience { get; set; } = string.Empty;

    [Required(ErrorMessage = "Jwt:SecretKey is required")]
    [MinLength(32, ErrorMessage = "Jwt:SecretKey must be at least 32 bytes long")]
    public string SecretKey { get; set; } = string.Empty;
}
