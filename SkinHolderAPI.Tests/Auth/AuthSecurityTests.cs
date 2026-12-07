using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using MySql.Data.MySqlClient;
using SkinHolderAPI.Application.Auth;
using SkinHolderAPI.DTOs.Auth;
using SkinHolderAPI.Models;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using static SkinHolderAPI.Tests.Auth.AuthTestHost;

namespace SkinHolderAPI.Tests.Auth;

public partial class AuthIntegrationTests
{
    [Fact]
    public async Task Login_RejectsBothRetiredPasswordFormatsWithInvalidCredentials()
    {
        await using var host = await AuthTestHost.CreateAsync();
        var digest = Convert.ToHexString(SHA512.HashData(Encoding.UTF8.GetBytes(AuthTestHost.Password)));
        var wrapped = "w1$" + new PasswordLogic().Hash(new User(), digest);
        await host.ExecuteAsync("INSERT INTO users (username, passwordhash) VALUES ('legacy.sha512', @digest), ('legacy.wrapped', @wrapped)",
            new MySqlParameter("@digest", digest), new MySqlParameter("@wrapped", wrapped));
        using var client = host.CreateClient();

        foreach (var username in new[] { "legacy.sha512", "legacy.wrapped" })
        {
            using var response = await AttemptLoginAsync(client, username, AuthTestHost.Password);
            await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "invalid_credentials");
        }

        Assert.Equal(0L, Convert.ToInt64(await host.ScalarAsync("SELECT COUNT(*) FROM sessions"), CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Sessions_OnlyOwnerCanListAndRevoke()
    {
        const string otherUser = "otra.cuenta";
        await using var host = await AuthTestHost.CreateAsync();
        await host.AddUserAsync(otherUser);
        using var client = host.CreateClient();
        var owner = await LoginAsync(client);
        var other = await LoginAsync(client, username: otherUser);

        using var list = await SendAsync(client, HttpMethod.Get, "/auth/sessions", other.AccessToken);
        Assert.Equal(other.SessionId, Assert.Single(await ReadAsync<AuthSessionDto[]>(list)).Id);
        using var removed = await SendAsync(client, HttpMethod.Delete, $"/auth/sessions/{owner.SessionId}", other.AccessToken);
        await AssertProblemAsync(removed, HttpStatusCode.NotFound, "session_not_found");
        Assert.Equal(0L, Convert.ToInt64(await host.ScalarAsync("SELECT COUNT(*) FROM sessions WHERE revokedat IS NOT NULL"), CultureInfo.InvariantCulture));
        using var profile = await SendAsync(client, HttpMethod.Get, "/auth/me", owner.AccessToken);
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
    }

    [Fact]
    public async Task Bearer_RejectsInvalidAlgorithmSignatureClaimsLifetimeAndSessionOwner()
    {
        const string otherUser = "otra.cuenta";
        await using var host = await AuthTestHost.CreateAsync();
        await host.AddUserAsync(otherUser);
        using var client = host.CreateClient();
        var owner = await LoginAsync(client);
        var other = await LoginAsync(client, username: otherUser);
        var handler = new JsonWebTokenHandler();
        var original = handler.ReadJsonWebToken(owner.AccessToken);

        SecurityTokenDescriptor Descriptor() => new()
        {
            Issuer = original.Issuer,
            Audience = original.Audiences.Single(),
            IssuedAt = original.IssuedAt,
            NotBefore = original.ValidFrom,
            Expires = original.ValidTo,
            SigningCredentials = new SigningCredentials(host.SigningKey, SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                ["sub"] = original.Subject,
                ["sid"] = owner.SessionId.ToString()
            }
        };

        using var accepted = await SendAsync(client, HttpMethod.Get, "/auth/me", handler.CreateToken(Descriptor()));
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);

        var unsigned = Descriptor();
        unsigned.SigningCredentials = null;
        var hs512 = Descriptor();
        hs512.SigningCredentials = new SigningCredentials(host.SigningKey, SecurityAlgorithms.HmacSha512);
        var wrongKey = Descriptor();
        wrongKey.SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)), SecurityAlgorithms.HmacSha256);
        var wrongIssuer = Descriptor();
        wrongIssuer.Issuer = "incorrect-issuer";
        var wrongAudience = Descriptor();
        wrongAudience.Audience = "incorrect-audience";
        var expired = Descriptor();
        expired.IssuedAt = expired.NotBefore = original.IssuedAt.AddMinutes(-11);
        expired.Expires = original.IssuedAt.AddMinutes(-1);
        var wrongOwner = Descriptor();
        wrongOwner.Claims["sid"] = other.SessionId.ToString();

        foreach (var descriptor in new[] { unsigned, hs512, wrongKey, wrongIssuer, wrongAudience, expired, wrongOwner })
            await AssertBearerRejectedAsync(client, handler.CreateToken(descriptor));

        using var otherProfile = await SendAsync(client, HttpMethod.Get, "/auth/me", other.AccessToken);
        Assert.Equal(HttpStatusCode.OK, otherProfile.StatusCode);
    }

    [Theory]
    [InlineData("PUT", "/UserSettings/password")]
    [InlineData("DELETE", "/UserSettings/account")]
    public async Task UserSettings_SharesLoginLockoutAndClearsItAfterSuccess(string method, string path)
    {
        await using var host = await AuthTestHost.CreateAsync(new() { ["Auth:Lockout:FreeAttempts"] = "2" });
        using var client = host.CreateClient();
        var session = await LoginAsync(client);

        Task<HttpResponseMessage> SubmitAsync(string password) => SendAsync(client, new HttpMethod(method), path, session.AccessToken,
            new { currentPassword = password, newPassword = "contraseña de reemplazo" });

        using var wrongLogin = await AttemptLoginAsync(client, AuthTestHost.Username.ToUpperInvariant(), "incorrecta");
        await AssertProblemAsync(wrongLogin, HttpStatusCode.Unauthorized, "invalid_credentials");
        using var wrongCurrentPassword = await SubmitAsync("incorrecta");
        await AssertProblemAsync(wrongCurrentPassword, HttpStatusCode.BadRequest, "invalid_current_password");
        var lockedUntil = await host.ScalarAsync("SELECT lockeduntil FROM loginlockouts");
        Assert.IsType<DateTime>(lockedUntil);

        using var blockedLogin = await AttemptLoginAsync(client, AuthTestHost.Username, AuthTestHost.Password);
        await AssertProblemAsync(blockedLogin, HttpStatusCode.TooManyRequests, "locked_out");
        Assert.Equal(TimeSpan.FromMinutes(1), blockedLogin.Headers.RetryAfter?.Delta);
        using var blockedSettings = await SubmitAsync(AuthTestHost.Password);
        await AssertProblemAsync(blockedSettings, HttpStatusCode.TooManyRequests, "locked_out");
        Assert.Equal(TimeSpan.FromMinutes(1), blockedSettings.Headers.RetryAfter?.Delta);
        Assert.Equal(2, await host.ScalarAsync("SELECT failedattempts FROM loginlockouts"));
        Assert.Equal(lockedUntil, await host.ScalarAsync("SELECT lockeduntil FROM loginlockouts"));

        host.Clock.Advance(TimeSpan.FromMinutes(1));
        using var success = await SubmitAsync(AuthTestHost.Password);
        Assert.Equal(HttpStatusCode.NoContent, success.StatusCode);
        Assert.Null(await host.ScalarAsync("SELECT failedattempts FROM loginlockouts"));
    }

    [Fact]
    public async Task Turnstile_FailedVerificationDoesNotIncrementLockout()
    {
        await using var host = await AuthTestHost.CreateAsync(new() { ["Turnstile:SecretKey"] = "test-placeholder" },
            turnstileHandler: () => new RejectTurnstileHandler());
        using var client = host.CreateClient();
        using var wrongLogin = await AttemptLoginAsync(client, AuthTestHost.Username, "incorrecta");
        await AssertProblemAsync(wrongLogin, HttpStatusCode.Unauthorized, "invalid_credentials");

        using var web = await SendAsync(client, HttpMethod.Post, "/auth/login", body: new
        {
            username = AuthTestHost.Username,
            password = "incorrecta",
            client = "web",
            turnstileToken = "test-placeholder"
        });

        await AssertProblemAsync(web, HttpStatusCode.BadRequest, "turnstile_failed");
        Assert.Equal(1, await host.ScalarAsync("SELECT failedattempts FROM loginlockouts"));
    }

    [Fact]
    public async Task ChangePassword_WebSessionRequiresTurnstileWithChangePasswordAction()
    {
        await using var host = await AuthTestHost.CreateAsync(TurnstileSettings(), turnstileHandler: () => new ActionTurnstileHandler());
        using var client = host.CreateClient();
        using var wrongLoginAction = await LoginWebAsync(client, TurnstileActions.ChangePassword);
        await AssertProblemAsync(wrongLoginAction, HttpStatusCode.BadRequest, "turnstile_failed");
        using var login = await LoginWebAsync(client, TurnstileActions.Login);
        var web = await ReadAsync<TokenResponse>(login);

        using var missing = await ChangePasswordAsync(client, web.AccessToken, AuthTestHost.Password, null);
        await AssertProblemAsync(missing, HttpStatusCode.BadRequest, "turnstile_required");
        using var loginAction = await ChangePasswordAsync(client, web.AccessToken, AuthTestHost.Password, TurnstileActions.Login);
        await AssertProblemAsync(loginAction, HttpStatusCode.BadRequest, "turnstile_failed");
        using var changed = await ChangePasswordAsync(client, web.AccessToken, AuthTestHost.Password, TurnstileActions.ChangePassword);

        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        await LoginAsync(client, ReplacementPassword);
    }

    [Fact]
    public async Task ChangePassword_RejectedTurnstileSkipsPasswordCheckAndLockout()
    {
        await using var host = await AuthTestHost.CreateAsync(TurnstileSettings(), turnstileHandler: () => new ActionTurnstileHandler());
        using var client = host.CreateClient();
        using var login = await LoginWebAsync(client, TurnstileActions.Login);
        var web = await ReadAsync<TokenResponse>(login);
        using var wrongLogin = await AttemptLoginAsync(client, AuthTestHost.Username, "incorrecta");
        await AssertProblemAsync(wrongLogin, HttpStatusCode.Unauthorized, "invalid_credentials");

        using var rejected = await ChangePasswordAsync(client, web.AccessToken, "incorrecta", "rejected");

        await AssertProblemAsync(rejected, HttpStatusCode.BadRequest, "turnstile_failed");
        Assert.Equal(1, await host.ScalarAsync("SELECT failedattempts FROM loginlockouts"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Desktop")]
    [InlineData("other")]
    public async Task ChangePassword_UnknownOrMissingClientClaimRequiresTurnstile(string? clientClaim)
    {
        await using var host = await AuthTestHost.CreateAsync(TurnstileSettings(), turnstileHandler: () => new RejectTurnstileHandler());
        using var client = host.CreateClient();
        var session = await LoginAsync(client);
        var handler = new JsonWebTokenHandler();
        var original = handler.ReadJsonWebToken(session.AccessToken);
        var claims = new Dictionary<string, object>
        {
            ["sub"] = original.Subject,
            ["sid"] = session.SessionId.ToString()
        };
        if (clientClaim is not null) claims["client"] = clientClaim;
        var token = handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = original.Issuer,
            Audience = original.Audiences.Single(),
            IssuedAt = original.IssuedAt,
            NotBefore = original.ValidFrom,
            Expires = original.ValidTo,
            SigningCredentials = new SigningCredentials(host.SigningKey, SecurityAlgorithms.HmacSha256),
            Claims = claims
        });

        using var response = await ChangePasswordAsync(client, token, AuthTestHost.Password, null);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "turnstile_required");
    }

    [Fact]
    public async Task ChangePassword_WebSessionIgnoresClientInBody()
    {
        await using var host = await AuthTestHost.CreateAsync(TurnstileSettings(), turnstileHandler: () => new ActionTurnstileHandler());
        using var client = host.CreateClient();
        using var login = await LoginWebAsync(client, TurnstileActions.Login);
        var web = await ReadAsync<TokenResponse>(login);

        using var response = await SendAsync(client, HttpMethod.Put, "/UserSettings/password", web.AccessToken,
            new { currentPassword = AuthTestHost.Password, newPassword = ReplacementPassword, client = "desktop" });

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "turnstile_required");
    }

    [Theory]
    [InlineData("desktop")]
    [InlineData("android")]
    public async Task ChangePassword_NativeSessionSkipsTurnstile(string clientType)
    {
        await using var host = await AuthTestHost.CreateAsync(TurnstileSettings(), turnstileHandler: () => new RejectTurnstileHandler());
        using var client = host.CreateClient();
        using var login = await SendAsync(client, HttpMethod.Post, "/auth/login", body: new
        {
            username = AuthTestHost.Username,
            password = AuthTestHost.Password,
            client = clientType
        });
        var session = await ReadAsync<TokenResponse>(login);

        using var changed = await ChangePasswordAsync(client, session.AccessToken, AuthTestHost.Password, null);

        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
    }

    [Fact]
    public async Task Login_DisabledUserIsRevokedOnlyAfterCorrectPassword()
    {
        await using var host = await AuthTestHost.CreateAsync();
        using var client = host.CreateClient();
        await LoginAsync(client);
        await host.ExecuteAsync("UPDATE users SET isbanned = TRUE");

        using var wrongLogin = await AttemptLoginAsync(client, AuthTestHost.Username, "incorrecta");
        await AssertProblemAsync(wrongLogin, HttpStatusCode.Unauthorized, "invalid_credentials");
        Assert.Equal(DBNull.Value, await host.ScalarAsync("SELECT revokedat FROM sessions"));

        using var correctLogin = await AttemptLoginAsync(client, AuthTestHost.Username, AuthTestHost.Password);
        await AssertProblemAsync(correctLogin, HttpStatusCode.Unauthorized, "invalid_credentials");
        Assert.Equal("user_disabled", await host.ScalarAsync("SELECT revokereason FROM sessions"));
    }

    [Fact]
    public async Task Logout_DifferentSecretRevokesSessionAsReuse()
    {
        await using var host = await AuthTestHost.CreateAsync();
        using var client = host.CreateClient();
        var session = await LoginAsync(client);
        var (otherSecret, _) = RefreshToken.Create(session.SessionId);

        using var logout = await PostRefreshTokenAsync(client, "/auth/logout", otherSecret);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal("token_reuse", await host.ScalarAsync("SELECT revokereason FROM sessions"));
        await AssertBearerRejectedAsync(client, session.AccessToken);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Refresh_RejectsSessionsAtIdleAndAbsoluteExpiry(bool renewBeforeIdleExpiry)
    {
        await using var host = await AuthTestHost.CreateAsync(new()
        {
            ["Auth:Clients:desktop:IdleDays"] = "1",
            ["Auth:Clients:desktop:AbsoluteDays"] = "2"
        });
        using var client = host.CreateClient();
        var session = await LoginAsync(client);
        var expiresAt = session.RefreshTokenExpiresAt;
        if (renewBeforeIdleExpiry)
        {
            for (var renewal = 0; renewal < 2; renewal++)
            {
                host.Clock.Advance(TimeSpan.FromHours(18));
                using var renewed = await PostRefreshTokenAsync(client, "/auth/refresh", session.RefreshToken);
                session = await ReadAsync<TokenResponse>(renewed);
            }

            Assert.Equal(expiresAt.AddDays(1), session.RefreshTokenExpiresAt);
            host.Clock.Advance(TimeSpan.FromHours(12));
        }
        else
        {
            host.Clock.Advance(TimeSpan.FromDays(1));
        }

        using var rejected = await PostRefreshTokenAsync(client, "/auth/refresh", session.RefreshToken);
        await AssertProblemAsync(rejected, HttpStatusCode.Unauthorized, "invalid_refresh_token");
    }

    [Fact]
    public async Task AuthCleanup_RemovesOldRowsOnStartup()
    {
        await using var host = await AuthTestHost.CreateAsync();
        await host.ExecuteAsync("""
            INSERT INTO sessions (publicid, userid, client, ipaddress, refreshtokenhash, createdat, lastusedat, expiresat, absoluteexpiresat)
            SELECT UUID(), userid, 'desktop', '127.0.0.1', RANDOM_BYTES(32),
                UTC_TIMESTAMP() - INTERVAL 500 DAY, UTC_TIMESTAMP() - INTERVAL 500 DAY,
                UTC_TIMESTAMP() - INTERVAL 470 DAY, UTC_TIMESTAMP() - INTERVAL 320 DAY FROM users;
            INSERT INTO loginlockouts (username, failedattempts, lastfailureat)
            VALUES ('old.lockout', 1, UTC_TIMESTAMP() - INTERVAL 2 DAY), ('current.lockout', 1, UTC_TIMESTAMP());
            """);
        using var client = host.CreateClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, CancellationToken);

        while (await host.ScalarAsync("SELECT failedattempts FROM loginlockouts WHERE username = 'old.lockout'") is not null)
            await Task.Delay(TimeSpan.FromMilliseconds(50), cancellation.Token);

        Assert.Equal(0L, Convert.ToInt64(await host.ScalarAsync("SELECT COUNT(*) FROM sessions"), CultureInfo.InvariantCulture));
        Assert.Equal(1, await host.ScalarAsync("SELECT failedattempts FROM loginlockouts WHERE username = 'current.lockout'"));
    }

    private const string ReplacementPassword = "contraseña completamente distinta";

    private static Dictionary<string, string?> TurnstileSettings() => new()
    {
        ["Turnstile:SecretKey"] = "test-placeholder",
        ["Turnstile:AllowedHostnames:0"] = "example.com"
    };

    private static Task<HttpResponseMessage> LoginWebAsync(HttpClient client, string turnstileToken) =>
        SendAsync(client, HttpMethod.Post, "/auth/login", body: new
        {
            username = AuthTestHost.Username,
            password = AuthTestHost.Password,
            client = "web",
            turnstileToken
        });

    private static Task<HttpResponseMessage> ChangePasswordAsync(HttpClient client, string accessToken, string currentPassword,
        string? turnstileToken) =>
        SendAsync(client, HttpMethod.Put, "/UserSettings/password", accessToken,
            new { currentPassword, newPassword = ReplacementPassword, turnstileToken });

    private sealed class RejectTurnstileHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { success = false }) });
    }

    private sealed class ActionTurnstileHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var form = Assert.IsType<FormUrlEncodedContent>(request.Content);
            var token = QueryHelpers.ParseQuery(await form.ReadAsStringAsync(cancellationToken))["response"].ToString();
            var success = token is TurnstileActions.Login or TurnstileActions.ChangePassword;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { success, hostname = "example.com", action = token })
            };
        }
    }
}
