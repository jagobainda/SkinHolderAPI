namespace SkinHolderAPI.Application.Auth;

public record AuthError(int Status, string Code, string Title, int? RetryAfter = null);

public static class AuthErrors
{
    public const string ValidationFailed = "validation_failed";

    public static readonly AuthError InvalidCredentials = new(401, "invalid_credentials", "Credenciales no válidas");
    public static readonly AuthError InvalidRefreshToken = new(401, "invalid_refresh_token", "Token de renovación no válido");
    public static readonly AuthError InvalidCurrentPassword = new(400, "invalid_current_password", "La contraseña actual es incorrecta");
    public static readonly AuthError TurnstileRequired = new(400, "turnstile_required", "Se requiere un token de Turnstile");
    public static readonly AuthError TurnstileFailed = new(400, "turnstile_failed", "La verificación de Turnstile ha fallado");
    public static readonly AuthError TurnstileUnavailable = new(503, "turnstile_unavailable", "Turnstile no está disponible");
    public static readonly AuthError SessionNotFound = new(404, "session_not_found", "Sesión no encontrada");
    public static readonly AuthError RateLimited = new(429, "rate_limited", "Demasiadas peticiones");

    public static AuthError LockedOut(TimeSpan remaining) =>
        new(429, "locked_out", "Inicio de sesión temporalmente bloqueado", RetryAfterSeconds(remaining));

    public static int RetryAfterSeconds(TimeSpan remaining) => Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds));
}
