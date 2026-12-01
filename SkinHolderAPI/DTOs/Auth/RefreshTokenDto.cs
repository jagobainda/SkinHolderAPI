using System.ComponentModel.DataAnnotations;

namespace SkinHolderAPI.DTOs.Auth;

public class RefreshTokenDto
{
    [Required]
    public string RefreshToken { get; set; } = string.Empty;
}
