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
    /// <summary>Consulta el perfil del usuario autenticado.</summary>
    [HttpGet]
    [ProducesResponseType<UserInfoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<string>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetUserInfo(CancellationToken cancellationToken)
    {
        var userInfo = await userLogic.GetUserInfoAsync(User.GetUserId(), cancellationToken);

        if (userInfo == null) return NotFound("Usuario no encontrado.");

        return Ok(userInfo);
    }

    /// <summary>Cambia la contraseña actual y revoca las demás sesiones del usuario.</summary>
    /// <response code="429">Cuenta temporalmente bloqueada (locked_out) o límite de peticiones alcanzado (rate_limited).</response>
    [HttpPut("password")]
    [EnableRateLimiting(RateLimitPolicies.Sensitive)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordDto dto, CancellationToken cancellationToken)
    {
        if (dto.CurrentPassword == dto.NewPassword)
            return AuthHttp.AuthValidationProblem("newPassword", "La nueva contraseña debe ser distinta de la actual.");

        var error = await userLogic.ChangePasswordAsync(User.GetUserId(), User.GetSessionId(), dto, cancellationToken);
        return error is null ? NoContent() : this.AuthProblem(error);
    }

    /// <summary>Desactiva la cuenta y elimina todas sus sesiones tras verificar la contraseña actual.</summary>
    /// <response code="429">Cuenta temporalmente bloqueada (locked_out) o límite de peticiones alcanzado (rate_limited).</response>
    [HttpDelete("account")]
    [EnableRateLimiting(RateLimitPolicies.Sensitive)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> DeleteAccount([FromBody] DeleteAccountDto dto, CancellationToken cancellationToken)
    {
        var error = await userLogic.DeleteAccountAsync(User.GetUserId(), dto, cancellationToken);
        return error is null ? NoContent() : this.AuthProblem(error);
    }
}
