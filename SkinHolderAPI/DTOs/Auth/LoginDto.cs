using System.ComponentModel.DataAnnotations;

namespace SkinHolderAPI.DTOs.Auth;

public class LoginDto
{
    public const string NoNullCharacters = @"^[^\x00]*$";

    [RegularExpression(NoNullCharacters)]
    public string Username { get; set; } = string.Empty;

    [Required(AllowEmptyStrings = true)]
    [StringLength(128, MinimumLength = 1)]
    public string Password { get; set; } = string.Empty;

    public string Client { get; set; } = string.Empty;

    [StringLength(100), RegularExpression(NoNullCharacters)]
    public string? DeviceName { get; set; }

    public string? TurnstileToken { get; set; }
}
