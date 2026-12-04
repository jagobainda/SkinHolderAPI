using System.ComponentModel.DataAnnotations;

namespace SkinHolderAPI.DTOs.Users;

public class DeleteAccountDto
{
    [Required(AllowEmptyStrings = true)]
    [StringLength(128, MinimumLength = 1)]
    public string CurrentPassword { get; set; } = string.Empty;
}
