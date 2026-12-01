using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SkinHolderAPI.Application.Auth;
using SkinHolderAPI.DTOs.Auth;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.Controllers;

[ApiController]
[Route("auth")]
[Authorize]
public class AuthController(IAuthLogic authLogic, ISessionLogic sessions) : ControllerBase
{
    /// <summary>Inicia sesión y emite un par de tokens para el cliente indicado.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Login([FromBody] LoginDto request, CancellationToken cancellationToken)
    {
        request.Username = request.Username.Trim();
        if (request.Username.Length is < 1 or > 30)
            return AuthHttp.AuthValidationProblem("username", "El nombre de usuario debe tener entre 1 y 30 caracteres.");

        if (request.Client is not ("web" or "desktop" or "android"))
            return AuthHttp.AuthValidationProblem("client", "El cliente debe ser web, desktop o android.");

        var (tokens, error) = await authLogic.LoginAsync(request, HttpContext.RemoteIp(), HttpContext.SessionUserAgent(), cancellationToken);
        return error is null ? Ok(tokens) : this.AuthProblem(error);
    }

    /// <summary>Rota el token de renovación y emite un par de tokens para la misma sesión.</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Refresh)]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokenDto request, CancellationToken cancellationToken)
    {
        var tokens = await sessions.RefreshAsync(request.RefreshToken, HttpContext.RemoteIp(), HttpContext.SessionUserAgent(), cancellationToken);
        return tokens is not null ? Ok(tokens) : this.AuthProblem(AuthErrors.InvalidRefreshToken);
    }

    /// <summary>Cierra la sesión identificada por el token de renovación.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Refresh)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Logout([FromBody] RefreshTokenDto request, CancellationToken cancellationToken)
    {
        await sessions.LogoutAsync(request.RefreshToken, cancellationToken);
        return NoContent();
    }

    /// <summary>Cierra todas las sesiones del usuario, incluida la sesión actual.</summary>
    [HttpPost("logout-all")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> LogoutAll(CancellationToken cancellationToken)
    {
        await sessions.LogoutAllAsync(User.GetUserId(), cancellationToken);
        return NoContent();
    }

    /// <summary>Consulta el perfil del usuario y los datos de la sesión actual.</summary>
    [HttpGet("me")]
    [ProducesResponseType<AuthMeDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        var profile = await sessions.GetMeAsync(User.GetUserId(), User.GetSessionId(), cancellationToken);
        return profile is not null ? Ok(profile) : Challenge();
    }

    /// <summary>Lista las sesiones activas del usuario por orden de uso reciente.</summary>
    [HttpGet("sessions")]
    [ProducesResponseType<IReadOnlyList<AuthSessionDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> GetSessions(CancellationToken cancellationToken) =>
        Ok(await sessions.ListAsync(User.GetUserId(), User.GetSessionId(), cancellationToken));

    /// <summary>Revoca una sesión activa del usuario mediante su identificador público.</summary>
    [HttpDelete("sessions/{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> DeleteSession(string id, CancellationToken cancellationToken)
    {
        var revoked = Guid.TryParseExact(id, "D", out var sessionId) &&
            await sessions.DeleteAsync(User.GetUserId(), sessionId, cancellationToken);
        return revoked ? NoContent() : this.AuthProblem(AuthErrors.SessionNotFound);
    }
}
