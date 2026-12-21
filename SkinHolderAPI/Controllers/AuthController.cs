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
    [EndpointSummary("Inicia sesión y emite un par de tokens para el cliente indicado.")]
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests, Description = "Cuenta temporalmente bloqueada (locked_out) o límite de peticiones alcanzado (rate_limited).")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> Login([FromBody] LoginDto request, CancellationToken cancellationToken)
    {
        request.Username = request.Username.Trim();
        if (request.Username.Length is < 1 or > 30)
            return AuthHttp.AuthValidationProblem("username", "El nombre de usuario debe tener entre 1 y 30 caracteres.");

        if (request.Client is not ("web" or "desktop" or "android" or "cli"))
            return AuthHttp.AuthValidationProblem("client", "El cliente debe ser web, desktop, android o cli.");

        var (tokens, error) = await authLogic.LoginAsync(request, HttpContext.RemoteIp(), HttpContext.SessionUserAgent(), cancellationToken);
        return error is null ? Ok(tokens) : this.AuthProblem(error);
    }

    [EndpointSummary("Rota el token de renovación y emite un par de tokens para la misma sesión.")]
    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Refresh)]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokenDto request, CancellationToken cancellationToken)
    {
        var tokens = await sessions.RefreshAsync(request.RefreshToken, HttpContext.RemoteIp(), HttpContext.SessionUserAgent(), cancellationToken);
        return tokens is not null ? Ok(tokens) : this.AuthProblem(AuthErrors.InvalidRefreshToken);
    }

    [EndpointSummary("Cierra la sesión identificada por el token de renovación.")]
    [HttpPost("logout")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Refresh)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Logout([FromBody] RefreshTokenDto request, CancellationToken cancellationToken)
    {
        await sessions.LogoutAsync(request.RefreshToken, cancellationToken);
        return NoContent();
    }

    [EndpointSummary("Cierra todas las sesiones del usuario, incluida la sesión actual.")]
    [HttpPost("logout-all")]
    [EnableRateLimiting(RateLimitPolicies.Sessions)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(void), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> LogoutAll(CancellationToken cancellationToken)
    {
        await sessions.LogoutAllAsync(User.GetUserId(), cancellationToken);
        return NoContent();
    }

    [EndpointSummary("Consulta el perfil del usuario y los datos de la sesión actual.")]
    [HttpGet("me")]
    [ProducesResponseType<AuthMeDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(void), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        var profile = await sessions.GetMeAsync(User.GetUserId(), User.GetSessionId(), cancellationToken);
        return profile is not null ? Ok(profile) : Challenge();
    }

    [EndpointSummary("Lista las sesiones activas del usuario por orden de uso reciente.")]
    [HttpGet("sessions")]
    [ProducesResponseType<IReadOnlyList<AuthSessionDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(void), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetSessions(CancellationToken cancellationToken) =>
        Ok(await sessions.ListAsync(User.GetUserId(), User.GetSessionId(), cancellationToken));

    [EndpointSummary("Revoca una sesión activa del usuario mediante su identificador público.")]
    [HttpDelete("sessions/{id}")]
    [EnableRateLimiting(RateLimitPolicies.Sessions)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(void), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> DeleteSession(string id, CancellationToken cancellationToken)
    {
        var revoked = Guid.TryParseExact(id, "D", out var sessionId) &&
            await sessions.DeleteAsync(User.GetUserId(), sessionId, cancellationToken);
        return revoked ? NoContent() : this.AuthProblem(AuthErrors.SessionNotFound);
    }
}
