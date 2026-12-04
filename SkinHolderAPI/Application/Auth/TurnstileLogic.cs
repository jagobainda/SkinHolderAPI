using Microsoft.Extensions.Options;
using System.Text.Json.Serialization;

namespace SkinHolderAPI.Application.Auth;

public class TurnstileLogic(HttpClient httpClient, IOptions<TurnstileOptions> options)
{
    public async Task<AuthError?> VerifyAsync(string? token, string expectedAction, string ipAddress, CancellationToken cancellationToken)
    {
        if (token?.Length > 2048) return AuthErrors.TurnstileFailed;
        if (string.IsNullOrWhiteSpace(token)) return AuthErrors.TurnstileRequired;

        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.SecretKey)) return AuthErrors.TurnstileUnavailable;

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["secret"] = settings.SecretKey,
            ["response"] = token,
            ["remoteip"] = ipAddress,
            ["idempotency_key"] = Guid.NewGuid().ToString()
        });

        try
        {
            using var response = await httpClient.PostAsync(
                "https://challenges.cloudflare.com/turnstile/v0/siteverify", form, cancellationToken);

            if (!response.IsSuccessStatusCode) return AuthErrors.TurnstileUnavailable;

            var result = await response.Content.ReadFromJsonAsync<SiteverifyResponse>(cancellationToken);
            if (result?.Success is null) return AuthErrors.TurnstileUnavailable;

            return result.Success.Value && result.Hostname is not null &&
                settings.AllowedHostnames.Contains(result.Hostname, StringComparer.OrdinalIgnoreCase) &&
                (!settings.VerifyAction || result.Action == expectedAction)
                ? null
                : AuthErrors.TurnstileFailed;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return AuthErrors.TurnstileUnavailable;
        }
    }

    private sealed record SiteverifyResponse(
        [property: JsonPropertyName("success")] bool? Success,
        [property: JsonPropertyName("hostname")] string? Hostname,
        [property: JsonPropertyName("action")] string? Action);
}
