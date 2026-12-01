using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SkinHolderAPI.Application.Users;
using SkinHolderAPI.DTOs.Users;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.Controllers;

[ApiController]
[Route("[controller]")]
[Authorize]
public class UserSettingsController(IUserLogic userLogic) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetUserInfo(CancellationToken cancellationToken)
    {
        var userInfo = await userLogic.GetUserInfoAsync(User.GetUserId(), cancellationToken);

        if (userInfo == null) return NotFound("Usuario no encontrado.");

        return Ok(userInfo);
    }

    [HttpPut("password")]
    [EnableRateLimiting(RateLimitPolicies.Sensitive)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordDto dto, CancellationToken cancellationToken)
    {
        if (dto.CurrentPassword == dto.NewPassword)
            return AuthHttp.AuthValidationProblem("newPassword", "La nueva contraseña debe ser distinta de la actual.");

        var error = await userLogic.ChangePasswordAsync(User.GetUserId(), User.GetSessionId(), dto, cancellationToken);
        return error is null ? NoContent() : this.AuthProblem(error);
    }

    [HttpDelete("account")]
    [EnableRateLimiting(RateLimitPolicies.Sensitive)]
    public async Task<IActionResult> DeleteAccount([FromBody] DeleteAccountDto dto, CancellationToken cancellationToken)
    {
        var error = await userLogic.DeleteAccountAsync(User.GetUserId(), dto, cancellationToken);
        return error is null ? NoContent() : this.AuthProblem(error);
    }
}
