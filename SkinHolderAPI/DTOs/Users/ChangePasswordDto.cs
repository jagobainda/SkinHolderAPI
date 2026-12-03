using System.ComponentModel.DataAnnotations;

namespace SkinHolderAPI.DTOs.Users;

public class ChangePasswordDto
{
    [Required(AllowEmptyStrings = true)]
    [StringLength(128, MinimumLength = 1)]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required(AllowEmptyStrings = true)]
    [StringLength(128, MinimumLength = 15)]
    public string NewPassword { get; set; } = string.Empty;

    public string? TurnstileToken { get; set; }
}
