using MySql.Data.MySqlClient;
using SkinHolderAPI.DTOs.Auth;
using SkinHolderAPI.DTOs.Stats;
using SkinHolderAPI.Tests.Auth;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace SkinHolderAPI.Tests.Stats;

public class AuthenticatedStatsTests
{
    [Fact]
    public async Task Login_RealBearerReturnsUserSummaryAndSessionActivityOverHttp()
    {
        const string otherUser = "otra.cuenta";
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuthTestHost.CreateAsync(useKestrel: true);
        await host.AddUserAsync(otherUser);
        using var client = host.CreateClient();

        async Task<TokenResponse> LoginAsync(string username, string clientType, string? deviceName)
        {
            using var response = await client.PostAsJsonAsync("/auth/login", new
            {
                username,
                password = AuthTestHost.Password,
                client = clientType,
                deviceName
            }, cancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return Assert.IsType<TokenResponse>(await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken));
        }

        var first = await LoginAsync(AuthTestHost.Username, "desktop", "Equipo de prueba");
        var current = await LoginAsync(AuthTestHost.Username, "desktop", "Equipo de prueba");
        var mobile = await LoginAsync(AuthTestHost.Username, "android", null);
        var other = await LoginAsync(otherUser, "desktop", "Equipo de prueba");
        await host.ExecuteAsync("""
            UPDATE sessions SET createdat = '2026-08-31 21:59:59', lastusedat = '2026-09-01 05:00:00' WHERE publicid = @first;
            UPDATE sessions SET createdat = '2026-08-31 22:00:00', lastusedat = '2026-09-01 04:00:00' WHERE publicid IN (@current, @other);
            UPDATE sessions SET createdat = '2026-08-31 23:00:00', lastusedat = '2026-08-31 23:00:00' WHERE publicid = @mobile;
            INSERT INTO registros (fechahora, totalsteam, totalgamerpay, totalcsfloat, userid)
            VALUES ('2026-09-01 00:00:00', 120, 110, 100, @userId), ('2026-09-01 00:00:00', 900, 0, 0, @otherUserId);
            """, new MySqlParameter("@first", first.SessionId.ToString()), new MySqlParameter("@current", current.SessionId.ToString()),
            new MySqlParameter("@other", other.SessionId.ToString()), new MySqlParameter("@mobile", mobile.SessionId.ToString()),
            new MySqlParameter("@userId", current.User.Id), new MySqlParameter("@otherUserId", other.User.Id));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", current.AccessToken);
        using var revoke = await client.DeleteAsync($"/auth/sessions/{first.SessionId}", cancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);

        var summary = Assert.IsType<StatsSummaryDto>(await client.GetFromJsonAsync<StatsSummaryDto>("/stats/summary", cancellationToken));
        Assert.Equal(1, summary.RegistroCount);
        Assert.Equal(120m, summary.Markets["steam"].Value);

        var activity = Assert.IsType<ActivityDto>(await client.GetFromJsonAsync<ActivityDto>("/stats/activity", cancellationToken));
        Assert.Equal(2, activity.Sessions.ByClient.Count);
        var desktop = Assert.Single(activity.Sessions.ByClientAndDevice, group => group.ClientType == "desktop");
        Assert.Equal("Equipo de prueba", desktop.Device);
        Assert.Equal(2, desktop.Count);
        Assert.Equal(1, desktop.ActiveCount);
        Assert.Equal(new DateTimeOffset(2026, 8, 31, 23, 59, 59, TimeSpan.FromHours(2)), desktop.FirstLoginAt);
        Assert.Equal(new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.FromHours(2)), desktop.LastLoginAt);
        Assert.Equal(new DateTimeOffset(2026, 9, 1, 7, 0, 0, TimeSpan.FromHours(2)), desktop.LastUsedAt);
        Assert.Equal(TimeSpan.FromHours(2), desktop.LastUsedAt.Offset);
        Assert.Null(Assert.Single(activity.Sessions.ByClientAndDevice, group => group.ClientType == "android").Device);
        Assert.Collection(activity.Sessions.Months,
            august => { Assert.Equal(8, august.Start.Month); Assert.Equal(1, august.Count); },
            september => { Assert.Equal(9, september.Start.Month); Assert.Equal(2, september.Count); });

        var filtered = Assert.IsType<ActivityDto>(await client.GetFromJsonAsync<ActivityDto>(
            "/stats/activity?from=2026-09-01&to=2026-09-01", cancellationToken));
        Assert.Equal(2, Assert.Single(filtered.Sessions.Months).Count);
        Assert.All(filtered.Sessions.ByClient, group => Assert.Equal(1, group.Count));

        var foreignSnapshotId = await host.ScalarAsync("SELECT registroid FROM registros WHERE userid = @id", new MySqlParameter("@id", other.User.Id));
        using var forbidden = await client.DeleteAsync($"/Registros?registroId={foreignSnapshotId}", cancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task Stats_ServeTrimmedContractOverHttpAndRemovedRoutesReturnNotFound()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuthTestHost.CreateAsync();
        using var client = host.CreateClient();
        using var login = await client.PostAsJsonAsync("/auth/login", new
        {
            username = AuthTestHost.Username,
            password = AuthTestHost.Password,
            client = "desktop"
        }, cancellationToken);
        var session = Assert.IsType<TokenResponse>(await login.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken));
        await host.ExecuteAsync("""
            INSERT INTO registros (fechahora, totalsteam, totalgamerpay, totalcsfloat, userid) VALUES
            ('2025-08-01 12:00:00', 50, 40, 30, @userId),
            ('2026-08-01 12:00:00', 100, 90, 80, @userId),
            ('2026-08-25 12:00:00', 120, 110, 100, @userId),
            ('2026-09-01 12:00:00', 150, 0, 120, @userId);
            """, new MySqlParameter("@userId", session.User.Id));
        var latestId = await host.ScalarAsync("SELECT MAX(registroid) FROM registros");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);

        var summary = await client.GetFromJsonAsync<JsonElement>("/stats/summary", cancellationToken);
        AssertKeys(summary, "invested", "profitLossIsApproximation", "distinctItems", "units", "registroCount", "lastRegistro", "bestMarkets",
            "markets", "changes");
        AssertKeys(summary.GetProperty("markets").GetProperty("steam"), "value", "profitLoss", "drawdown");
        var changes = summary.GetProperty("changes");
        AssertKeys(changes, "7d", "30d", "1y");
        AssertKeys(changes.GetProperty("7d"), "markets");
        AssertKeys(changes.GetProperty("7d").GetProperty("markets"), "steam", "gamerpay", "csfloat");
        Assert.Equal(30m, SteamChange(changes, "7d").GetProperty("absolute").GetDecimal());
        Assert.Equal(50m, SteamChange(changes, "30d").GetProperty("absolute").GetDecimal());
        AssertKeys(SteamChange(changes, "1y"), "absolute", "percent");
        Assert.Equal(200m, SteamChange(changes, "1y").GetProperty("percent").GetDecimal());
        Assert.Equal(JsonValueKind.Null, changes.GetProperty("7d").GetProperty("markets").GetProperty("gamerpay").ValueKind);

        var ranged = await client.GetFromJsonAsync<JsonElement>("/stats/summary?from=2026-08-20&to=2026-09-01&market=steam", cancellationToken);
        Assert.Equal(2, ranged.GetProperty("registroCount").GetInt32());
        Assert.Equal(30m, SteamChange(ranged.GetProperty("changes"), "7d").GetProperty("absolute").GetDecimal());
        Assert.Equal(JsonValueKind.Null, ranged.GetProperty("changes").GetProperty("30d").ValueKind);

        var evolution = await client.GetFromJsonAsync<JsonElement>("/stats/evolution?from=2026-08-01&to=2026-08-31&market=steam", cancellationToken);
        AssertKeys(evolution, "points", "investedLine", "isApproximation");
        Assert.Equal(2, evolution.GetProperty("points").GetArrayLength());
        AssertKeys(evolution.GetProperty("points")[0], "registro", "values");

        var items = await client.GetFromJsonAsync<JsonElement>("/stats/items", cancellationToken);
        AssertKeys(items, "registro", "baselines", "isApproximation", "holdings");
        AssertKeys(items.GetProperty("baselines"), "7d", "30d");

        var movers = await client.GetFromJsonAsync<JsonElement>("/stats/movers?market=steam", cancellationToken);
        AssertKeys(movers, "registro", "baseline", "markets");
        AssertKeys(movers.GetProperty("markets").GetProperty("steam"), "risersByPercent", "fallersByPercent");

        var attribution = await client.GetFromJsonAsync<JsonElement>($"/stats/attribution?registroId={latestId}", cancellationToken);
        AssertKeys(attribution, "baseline", "isApproximation", "items", "markets");

        var registros = await client.GetFromJsonAsync<JsonElement>("/stats/registros", cancellationToken);
        AssertKeys(registros.GetProperty("items")[0].GetProperty("previous"), "baseline", "markets");

        using var markets = await client.GetAsync("/stats/markets", cancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, markets.StatusCode);
        using var gamerPay = await client.PostAsJsonAsync("/ApiQuery/GetGamerPayPrices", new[] { "AK-47 | Redline (Field-Tested)" }, cancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, gamerPay.StatusCode);
    }

    private static JsonElement SteamChange(JsonElement changes, string period) =>
        changes.GetProperty(period).GetProperty("markets").GetProperty("steam");

    private static void AssertKeys(JsonElement element, params string[] keys) =>
        Assert.Equal(keys.Order(StringComparer.Ordinal), element.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
}
