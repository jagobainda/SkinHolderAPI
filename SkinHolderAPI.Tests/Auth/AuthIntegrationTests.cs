using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Npgsql;
using SkinHolderAPI.Application.Auth;
using SkinHolderAPI.DTOs.Auth;
using SkinHolderAPI.Models;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using static SkinHolderAPI.Tests.Auth.AuthTestHost;

namespace SkinHolderAPI.Tests.Auth;

public partial class AuthIntegrationTests
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("desktop", 30, 180)]
    [InlineData("cli", 30, 365)]
    public async Task LoginRefreshReuseLogoutAndLogoutAll_UseClientLifetimesAndRevokeCachedAccessTokens(string clientType, int idleDays, int absoluteDays)
    {
        await using var host = await AuthTestHost.CreateAsync();
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "192.0.2.10");
        client.DefaultRequestHeaders.UserAgent.ParseAdd("AuthTest/1.0");

        var initial = await LoginAsync(client, clientType: clientType);

        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(initial.AccessToken);
        Assert.Equal("HS256", jwt.Alg);
        Assert.Equal("SkinHolderAPI", jwt.Issuer);
        Assert.Equal("SkinHolderClients", Assert.Single(jwt.Audiences));
        Assert.Equal("1", jwt.Subject);
        Assert.Equal(AuthTestHost.Username, jwt.GetClaim("name").Value);
        Assert.Equal(initial.SessionId.ToString(), jwt.GetClaim("sid").Value);
        Assert.Equal(clientType, jwt.GetClaim("client").Value);
        Assert.True(Guid.TryParse(jwt.Id, out _));
        Assert.Equal(TimeSpan.FromMinutes(10), jwt.ValidTo - jwt.IssuedAt);
        Assert.Equal(DateTimeKind.Utc, initial.AccessTokenExpiresAt.Kind);
        Assert.Equal(DateTimeKind.Utc, initial.RefreshTokenExpiresAt.Kind);

        using var me = await SendAsync(client, HttpMethod.Get, "/auth/me", initial.AccessToken);
        var profile = await ReadAsync<AuthMeDto>(me);
        Assert.Equal(1, profile.Id);
        Assert.Equal(AuthTestHost.Username, profile.Username);
        Assert.Equal(clientType, profile.Client);
        Assert.Equal(initial.SessionId, profile.SessionId);
        Assert.Equal(TimeSpan.FromHours(1), profile.CreatedAt.Offset);
        Assert.Equal(16, profile.CreatedAt.Hour);

        using var sessions = await SendAsync(client, HttpMethod.Get, "/auth/sessions", initial.AccessToken);
        var session = Assert.Single(await ReadAsync<List<AuthSessionDto>>(sessions));
        Assert.Equal(initial.SessionId, session.Id);
        Assert.True(session.Current);
        Assert.Equal(clientType, session.Client);
        Assert.Equal("Integration test", session.DeviceName);
        Assert.Equal("192.0.2.10", session.IpAddress);
        Assert.Equal("AuthTest/1.0", session.UserAgent);
        Assert.Equal(DateTimeKind.Utc, session.CreatedAt.Kind);
        Assert.Equal(session.CreatedAt.AddDays(idleDays), initial.RefreshTokenExpiresAt);
        Assert.Equal(session.CreatedAt.AddDays(absoluteDays), await host.ScalarAsync("SELECT absoluteexpiresat FROM sessions"));

        var elapsed = TimeSpan.FromSeconds(5);
        host.Clock.Advance(elapsed);
        client.DefaultRequestHeaders.Remove("X-Forwarded-For");
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "192.0.2.11");
        using var refresh = await PostRefreshTokenAsync(client, "/auth/refresh", initial.RefreshToken);
        var rotated = await ReadAsync<TokenResponse>(refresh);
        Assert.Equal(initial.SessionId, rotated.SessionId);
        Assert.True(initial.RefreshToken != rotated.RefreshToken);
        Assert.True(initial.AccessToken != rotated.AccessToken);
        Assert.Equal(initial.RefreshTokenExpiresAt.Add(elapsed), rotated.RefreshTokenExpiresAt);
        var rotatedJwt = new JsonWebTokenHandler().ReadJsonWebToken(rotated.AccessToken);
        Assert.Equal(clientType, rotatedJwt.GetClaim("client").Value);
        Assert.Equal("192.0.2.11", await host.ScalarAsync("SELECT ipaddress FROM sessions"));

        using var replay = await PostRefreshTokenAsync(client, "/auth/refresh", initial.RefreshToken);
        await AssertProblemAsync(replay, HttpStatusCode.Unauthorized, "invalid_refresh_token");
        Assert.Equal("token_reuse", await host.ScalarAsync("SELECT revokereason FROM sessions"));
        await AssertBearerRejectedAsync(client, initial.AccessToken);
        await AssertBearerRejectedAsync(client, rotated.AccessToken);

        var logout = await LoginAsync(client, clientType: clientType);
        using var logoutResponse = await PostRefreshTokenAsync(client, "/auth/logout", logout.RefreshToken);
        Assert.Equal(HttpStatusCode.NoContent, logoutResponse.StatusCode);
        using var logoutAgain = await PostRefreshTokenAsync(client, "/auth/logout", logout.RefreshToken);
        Assert.Equal(HttpStatusCode.NoContent, logoutAgain.StatusCode);
        using var refreshAfterLogout = await PostRefreshTokenAsync(client, "/auth/refresh", logout.RefreshToken);
        await AssertProblemAsync(refreshAfterLogout, HttpStatusCode.Unauthorized, "invalid_refresh_token");
        await AssertBearerRejectedAsync(client, logout.AccessToken);

        var first = await LoginAsync(client, clientType: clientType);
        var second = await LoginAsync(client, clientType: clientType);
        using var logoutAll = await SendAsync(client, HttpMethod.Post, "/auth/logout-all", first.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, logoutAll.StatusCode);
        await AssertBearerRejectedAsync(client, first.AccessToken);
        await AssertBearerRejectedAsync(client, second.AccessToken);
    }

    [Fact]
    public async Task Refresh_ConcurrentAttemptsOnlyReturnOnePairAndRevokeIt()
    {
        await using var host = await AuthTestHost.CreateAsync();
        using var client = host.CreateClient();
        var initial = await LoginAsync(client);

        var responses = await Task.WhenAll(
            PostRefreshTokenAsync(client, "/auth/refresh", initial.RefreshToken),
            PostRefreshTokenAsync(client, "/auth/refresh", initial.RefreshToken));
        using var first = responses[0];
        using var second = responses[1];
        var accepted = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        var rejected = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Unauthorized);
        await AssertProblemAsync(rejected, HttpStatusCode.Unauthorized, "invalid_refresh_token");
        var rotated = await ReadAsync<TokenResponse>(accepted);
        await AssertBearerRejectedAsync(client, rotated.AccessToken);
    }

    [Fact]
    public async Task Login_ConcurrentLoginsSucceedWhileUpgradingPasswordIterations()
    {
        await using var host = await AuthTestHost.CreateAsync();
        var user = new User { Username = AuthTestHost.Username };
        var oldHasher = new PasswordHasher<User>(Options.Create(new PasswordHasherOptions { IterationCount = 100_000 }));
        var oldHash = oldHasher.HashPassword(user, AuthTestHost.Password);
        await host.ExecuteAsync("UPDATE users SET passwordhash = @hash WHERE username = @username",
            new NpgsqlParameter("@hash", oldHash), new NpgsqlParameter("@username", user.Username));
        using var client = host.CreateClient();

        var tokens = await Task.WhenAll(LoginAsync(client), LoginAsync(client));

        Assert.NotEqual(tokens[0].SessionId, tokens[1].SessionId);
        user.Passwordhash = Assert.IsType<string>(await host.ScalarAsync("SELECT passwordhash FROM users"));
        Assert.Equal(PasswordVerificationResult.Success, new PasswordLogic().Verify(user, AuthTestHost.Password));
    }

    [Fact]
    public async Task DisabledUser_IsRejectedAndAllActiveSessionsAreRevoked()
    {
        await using var host = await AuthTestHost.CreateAsync();
        using var client = host.CreateClient();
        var first = await LoginAsync(client);
        var second = await LoginAsync(client);
        using var cached = await SendAsync(client, HttpMethod.Get, "/auth/sessions", first.AccessToken);
        Assert.Equal(HttpStatusCode.OK, cached.StatusCode);

        await host.ExecuteAsync("UPDATE users SET isbanned = TRUE");
        using var denied = await PostRefreshTokenAsync(client, "/auth/refresh", first.RefreshToken);
        await AssertProblemAsync(denied, HttpStatusCode.Unauthorized, "invalid_refresh_token");
        await AssertBearerRejectedAsync(client, first.AccessToken);
        await AssertBearerRejectedAsync(client, second.AccessToken);
        using var login = await AttemptLoginAsync(client, AuthTestHost.Username, AuthTestHost.Password);
        await AssertProblemAsync(login, HttpStatusCode.Unauthorized, "invalid_credentials");
        Assert.Equal(2L, Convert.ToInt64(await host.ScalarAsync(
            "SELECT COUNT(*) FROM sessions WHERE revokereason = 'user_disabled'"), CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task DeleteSession_RevokesOwnSessionAndReturnsStable404ForInactiveOrUnknownSession()
    {
        await using var host = await AuthTestHost.CreateAsync();
        using var client = host.CreateClient();
        var first = await LoginAsync(client);
        var second = await LoginAsync(client);
        var path = $"/auth/sessions/{second.SessionId}";

        using var before = await SendAsync(client, HttpMethod.Get, "/auth/sessions", second.AccessToken);
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        using var removed = await SendAsync(client, HttpMethod.Delete, path, first.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        using var repeated = await SendAsync(client, HttpMethod.Delete, path, first.AccessToken);
        await AssertProblemAsync(repeated, HttpStatusCode.NotFound, "session_not_found");
        using var unknown = await SendAsync(client, HttpMethod.Delete, $"/auth/sessions/{Guid.NewGuid()}", first.AccessToken);
        await AssertProblemAsync(unknown, HttpStatusCode.NotFound, "session_not_found");
        await AssertBearerRejectedAsync(client, second.AccessToken);
    }

    [Fact]
    public async Task UserSettings_ChangesPasswordAndKeepsCurrentSessionThenDeletesAccountAndItsSessions()
    {
        const string replacement = "contraseña completamente distinta";
        await using var host = await AuthTestHost.CreateAsync();
        using var client = host.CreateClient();
        var current = await LoginAsync(client);
        var other = await LoginAsync(client);

        using var cached = await SendAsync(client, HttpMethod.Get, "/auth/sessions", other.AccessToken);
        Assert.Equal(HttpStatusCode.OK, cached.StatusCode);
        using var incorrect = await SendAsync(client, HttpMethod.Put, "/UserSettings/password", current.AccessToken,
            new { currentPassword = "incorrecta", newPassword = replacement });
        await AssertProblemAsync(incorrect, HttpStatusCode.BadRequest, "invalid_current_password");
        using var repeat = await SendAsync(client, HttpMethod.Put, "/UserSettings/password", current.AccessToken,
            new { currentPassword = AuthTestHost.Password, newPassword = AuthTestHost.Password });
        await AssertProblemAsync(repeat, HttpStatusCode.BadRequest, "validation_failed");
        using var changed = await SendAsync(client, HttpMethod.Put, "/UserSettings/password", current.AccessToken,
            new { currentPassword = AuthTestHost.Password, newPassword = replacement });
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.Equal("password_changed", await host.ScalarAsync("SELECT revokereason FROM sessions WHERE revokedat IS NOT NULL"));
        await AssertBearerRejectedAsync(client, other.AccessToken);
        using var profile = await SendAsync(client, HttpMethod.Get, "/UserSettings", current.AccessToken);
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);

        var renewed = await LoginAsync(client, replacement);
        using var deleted = await SendAsync(client, HttpMethod.Delete, "/UserSettings/account", current.AccessToken,
            new { currentPassword = replacement });
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(0L, Convert.ToInt64(await host.ScalarAsync("SELECT COUNT(*) FROM sessions"), CultureInfo.InvariantCulture));
        Assert.False(Assert.IsType<bool>(await host.ScalarAsync("SELECT isactive FROM users")));
        await AssertBearerRejectedAsync(client, current.AccessToken);
        await AssertBearerRejectedAsync(client, renewed.AccessToken);
    }

    [Fact]
    public async Task Lockout_EscalatesAndResetsForAnUnknownUsername()
    {
        await using var host = await AuthTestHost.CreateAsync(new() { ["RateLimiting:Login:PermitLimit"] = "100" });
        using var client = host.CreateClient();

        for (var attempt = 1; attempt < 5; attempt++)
        {
            using var invalid = await AttemptLoginAsync(client, "unknown.account", "incorrecta");
            await AssertProblemAsync(invalid, HttpStatusCode.Unauthorized, "invalid_credentials");
        }

        foreach (var seconds in new[] { 60, 120, 240, 480, 900, 900 })
        {
            using var triggeringFailure = await AttemptLoginAsync(client, "unknown.account", "incorrecta");
            await AssertProblemAsync(triggeringFailure, HttpStatusCode.Unauthorized, "invalid_credentials");
            using var locked = await AttemptLoginAsync(client, "  UNKNOWN.ACCOUNT  ", "incorrecta");
            await AssertProblemAsync(locked, HttpStatusCode.TooManyRequests, "locked_out");
            Assert.Equal(TimeSpan.FromSeconds(seconds), locked.Headers.RetryAfter?.Delta);
            host.Clock.Advance(TimeSpan.FromSeconds(seconds));
        }

        host.Clock.Advance(TimeSpan.FromHours(25));
        using var afterReset = await AttemptLoginAsync(client, "unknown.account", "incorrecta");
        await AssertProblemAsync(afterReset, HttpStatusCode.Unauthorized, "invalid_credentials");
        Assert.Equal(1, await host.ScalarAsync("SELECT failedattempts FROM loginlockouts WHERE username = @name",
            new NpgsqlParameter("@name", "unknown.account")));
        Assert.Equal(DBNull.Value, await host.ScalarAsync("SELECT lockeduntil FROM loginlockouts WHERE username = @name",
            new NpgsqlParameter("@name", "unknown.account")));
    }

    [Fact]
    public async Task RateLimiter_RejectsLoginByIpAndAppliesGlobalLimitToOtherEndpoints()
    {
        await using var host = await AuthTestHost.CreateAsync(new()
        {
            ["RateLimiting:Global:PermitLimit"] = "4",
            ["RateLimiting:Login:PermitLimit"] = "2"
        });
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "192.0.2.20");

        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var invalid = await AttemptLoginAsync(client, $"unknown{attempt}", "incorrecta");
            await AssertProblemAsync(invalid, HttpStatusCode.Unauthorized, "invalid_credentials");
        }

        using var loginRateLimited = await AttemptLoginAsync(client, "another.account", "incorrecta");
        await AssertProblemAsync(loginRateLimited, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.NotNull(loginRateLimited.Headers.RetryAfter?.Delta);

        client.DefaultRequestHeaders.Remove("X-Forwarded-For");
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "192.0.2.21");
        for (var attempt = 0; attempt < 4; attempt++)
        {
            using var unauthenticated = await SendAsync(client, HttpMethod.Get, "/UserSettings");
            Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        }

        using var globalRateLimited = await SendAsync(client, HttpMethod.Get, "/UserSettings");
        await AssertProblemAsync(globalRateLimited, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.NotNull(globalRateLimited.Headers.RetryAfter?.Delta);

        client.DefaultRequestHeaders.Remove("X-Forwarded-For");
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "192.0.2.22");
        Assert.NotNull(await LoginAsync(client));
    }

    [Fact]
    public async Task RateLimiter_AuthenticatedRequestsShareUserPartitionAcrossIps()
    {
        await using var host = await AuthTestHost.CreateAsync(new() { ["RateLimiting:Global:PermitLimit"] = "2" });
        using var client = host.CreateClient();
        var session = await LoginAsync(client);

        foreach (var ip in new[] { "192.0.2.21", "192.0.2.22" })
        {
            client.DefaultRequestHeaders.Remove("X-Forwarded-For");
            client.DefaultRequestHeaders.Add("X-Forwarded-For", ip);
            using var response = await SendAsync(client, HttpMethod.Get, "/auth/sessions", session.AccessToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        client.DefaultRequestHeaders.Remove("X-Forwarded-For");
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "192.0.2.23");
        using var limited = await SendAsync(client, HttpMethod.Get, "/auth/sessions", session.AccessToken);
        await AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate_limited");
    }

    [Fact]
    public async Task RateLimiter_SessionsPolicyLimitsRevocationsPerUserIndependentlyOfSessionListAndSensitive()
    {
        await using var host = await AuthTestHost.CreateAsync(new() { ["RateLimiting:Sessions:PermitLimit"] = "1" });
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "192.0.2.30");
        var current = await LoginAsync(client);
        var other = await LoginAsync(client);

        using var revoked = await SendAsync(client, HttpMethod.Delete, $"/auth/sessions/{other.SessionId}", current.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        using var limited = await SendAsync(client, HttpMethod.Post, "/auth/logout-all", current.AccessToken);
        await AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.NotNull(limited.Headers.RetryAfter?.Delta);

        client.DefaultRequestHeaders.Remove("X-Forwarded-For");
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "192.0.2.31");
        using var otherIp = await SendAsync(client, HttpMethod.Post, "/auth/logout-all", current.AccessToken);
        await AssertProblemAsync(otherIp, HttpStatusCode.TooManyRequests, "rate_limited");

        client.DefaultRequestHeaders.Remove("X-Forwarded-For");
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "192.0.2.30");
        await host.AddUserAsync("otro.usuario");
        var otherUser = await LoginAsync(client, username: "otro.usuario");
        using var ownQuota = await SendAsync(client, HttpMethod.Post, "/auth/logout-all", otherUser.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, ownQuota.StatusCode);

        using var sessions = await SendAsync(client, HttpMethod.Get, "/auth/sessions", current.AccessToken);
        Assert.Equal(current.SessionId, Assert.Single(await ReadAsync<List<AuthSessionDto>>(sessions)).Id);
        using var changed = await SendAsync(client, HttpMethod.Put, "/UserSettings/password", current.AccessToken,
            new { currentPassword = AuthTestHost.Password, newPassword = "contraseña completamente distinta" });
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
    }

    [Fact]
    public async Task AuthRoutes_ValidateJsonAndRemoveLegacyActions()
    {
        await using var host = await AuthTestHost.CreateAsync();
        using var client = host.CreateClient();

        using var oldLogin = await SendAsync(client, HttpMethod.Post, "/Auth/login", body: new
        {
            username = AuthTestHost.Username,
            password = AuthTestHost.Password
        });
        await AssertProblemAsync(oldLogin, HttpStatusCode.BadRequest, "validation_failed");
        using var malformedJson = new StringContent("{", Encoding.UTF8, "application/json");
        using var invalid = await client.PostAsync("/auth/login", malformedJson, CancellationToken);
        await AssertProblemAsync(invalid, HttpStatusCode.BadRequest, "validation_failed");
        using var malformedRefresh = await PostRefreshTokenAsync(client, "/auth/refresh", "malformed");
        await AssertProblemAsync(malformedRefresh, HttpStatusCode.Unauthorized, "invalid_refresh_token");
        using var unknownLogout = await PostRefreshTokenAsync(client, "/auth/logout", "malformed");
        Assert.Equal(HttpStatusCode.NoContent, unknownLogout.StatusCode);
        using var validate = await SendAsync(client, HttpMethod.Get, "/Auth/validate");
        Assert.Equal(HttpStatusCode.NotFound, validate.StatusCode);
        using var requestAccess = await SendAsync(client, HttpMethod.Post, "/Auth/requestAccess", body: "demo@example.com");
        Assert.Equal(HttpStatusCode.NotFound, requestAccess.StatusCode);
    }

    [Fact]
    public async Task RegressionSmoke_LegacyRoutesReturn404AndExistingEndpointsWorkWithJwt()
    {
        await using var host = await AuthTestHost.CreateAsync(useKestrel: true);
        using var client = await host.LoginAsync(AuthTestHost.Username);

        using var validate = await SendAsync(client, HttpMethod.Get, "/Auth/validate");
        Assert.Equal(HttpStatusCode.NotFound, validate.StatusCode);
        using var requestAccess = await SendAsync(client, HttpMethod.Post, "/Auth/requestAccess", body: "demo@example.com");
        Assert.Equal(HttpStatusCode.NotFound, requestAccess.StatusCode);
        using var varianceStats = await SendAsync(client, HttpMethod.Get, "/Registros/GetVarianceStats");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, varianceStats.StatusCode);
        using var external = await SendAsync(client, HttpMethod.Get, "/External/GetSteamPrices");
        Assert.Equal(HttpStatusCode.NotFound, external.StatusCode);
        using var csFloatPrices = await SendAsync(client, HttpMethod.Post, "/ApiQuery/GetCSFloatPrices", body: new[] { "Chroma Case" });
        Assert.Equal(HttpStatusCode.NotFound, csFloatPrices.StatusCode);
        using var itemPrecio = await SendAsync(client, HttpMethod.Post, "/ItemPrecio", body: Array.Empty<object>());
        Assert.Equal(HttpStatusCode.NotFound, itemPrecio.StatusCode);

        using var anonymous = host.CreateClient();
        using var home = await SendAsync(anonymous, HttpMethod.Get, "/");
        Assert.Equal(HttpStatusCode.OK, home.StatusCode);
    }

    [Fact]
    public async Task AuthRoutes_UseTurnstileOnlyForWebAndServeBearerOpenApiWithSummaries()
    {
        await using var host = await AuthTestHost.CreateAsync(environment: "Development");
        using var client = host.CreateClient();

        using var web = await SendAsync(client, HttpMethod.Post, "/auth/login", body: new
        {
            username = AuthTestHost.Username,
            password = AuthTestHost.Password,
            client = "web"
        });
        await AssertProblemAsync(web, HttpStatusCode.BadRequest, "turnstile_required");

        foreach (var clientName in new[] { "desktop", "android", "cli" })
        {
            using var native = await SendAsync(client, HttpMethod.Post, "/auth/login", body: new
            {
                username = AuthTestHost.Username,
                password = AuthTestHost.Password,
                client = clientName,
                turnstileToken = new string('t', 2049)
            });
            Assert.Equal(HttpStatusCode.OK, native.StatusCode);
        }

        using var swagger = await SendAsync(client, HttpMethod.Get, "/swagger/v1/swagger.json");
        var spec = await ReadAsync<JsonElement>(swagger);
        var bearer = spec.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer");
        Assert.Equal("bearer", bearer.GetProperty("scheme").GetString());
        var paths = spec.GetProperty("paths");
        Assert.NotNull(paths.GetProperty("/auth/login").GetProperty("post").GetProperty("summary").GetString());
        Assert.NotNull(paths.GetProperty("/auth/me").GetProperty("get").GetProperty("summary").GetString());
        Assert.Equal("Cuenta temporalmente bloqueada (locked_out) o límite de peticiones alcanzado (rate_limited).",
            paths.GetProperty("/auth/login").GetProperty("post").GetProperty("responses").GetProperty("429").GetProperty("description").GetString());
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("CLI")]
    public async Task Login_RejectsUnknownClientTypes(string clientType)
    {
        await using var host = await AuthTestHost.CreateAsync();
        using var client = host.CreateClient();

        using var response = await AttemptLoginAsync(client, AuthTestHost.Username, AuthTestHost.Password, clientType);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed");
    }

    private static Task<HttpResponseMessage> PostRefreshTokenAsync(HttpClient client, string path, string refreshToken) =>
        SendAsync(client, HttpMethod.Post, path, body: new { refreshToken });

    private static async Task AssertBearerRejectedAsync(HttpClient client, string token)
    {
        using var response = await SendAsync(client, HttpMethod.Get, "/auth/me", token);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync(CancellationToken));
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(CancellationToken);
        Assert.Equal(code, body.GetProperty("code").GetString());
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path,
        string? bearer = null, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (bearer is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        if (body is not null) request.Content = JsonContent.Create(body);
        return await client.SendAsync(request, CancellationToken);
    }
}
