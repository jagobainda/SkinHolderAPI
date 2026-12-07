using MySql.Data.MySqlClient;
using SkinHolderAPI.DTOs.Stats;
using SkinHolderAPI.Tests.Auth;
using SkinHolderAPI.Tests.Portfolio;
using System.Net;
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
        var userId = await host.UserIdAsync(AuthTestHost.Username);
        var otherUserId = await host.UserIdAsync(otherUser);
        using var first = await host.LoginAsync(AuthTestHost.Username);
        var firstId = (await host.ScalarAsync("SELECT publicid FROM sessions WHERE userid = @id", new MySqlParameter("@id", userId)))?.ToString();
        Assert.NotNull(firstId);
        using var client = await host.LoginAsync(AuthTestHost.Username);
        var currentId = await host.ScalarAsync("SELECT MAX(sessionid) FROM sessions WHERE userid = @id", new MySqlParameter("@id", userId));
        Assert.NotNull(currentId);
        using var mobile = await host.LoginAsync(AuthTestHost.Username);
        using var other = await host.LoginAsync(otherUser);
        await host.ExecuteAsync("""
            UPDATE sessions SET createdat = '2026-08-31 21:59:59', lastusedat = '2026-09-01 05:00:00', devicename = 'Equipo de prueba'
            WHERE publicid = @first;
            UPDATE sessions SET createdat = '2026-08-31 22:00:00', lastusedat = '2026-09-01 04:00:00', devicename = 'Equipo de prueba'
            WHERE sessionid = @current OR userid = @otherUserId;
            UPDATE sessions SET createdat = '2026-08-31 23:00:00', lastusedat = '2026-08-31 23:00:00', client = 'android', devicename = NULL
            WHERE userid = @userId AND sessionid > @current;
            INSERT INTO registros (fechahora, totalsteam, totalcsfloat, totalbuff, userid)
            VALUES ('2026-09-01 00:00:00', 120, 100, 110, @userId), ('2026-09-01 00:00:00', 900, NULL, NULL, @otherUserId);
            """, new MySqlParameter("@first", firstId), new MySqlParameter("@current", currentId),
            new MySqlParameter("@userId", userId), new MySqlParameter("@otherUserId", otherUserId));

        using var revoke = await client.DeleteAsync($"/auth/sessions/{firstId}", cancellationToken);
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

        var foreignSnapshotId = await host.ScalarAsync("SELECT registroid FROM registros WHERE userid = @id", new MySqlParameter("@id", otherUserId));
        using var inaccessible = await client.DeleteAsync($"/Registros/{foreignSnapshotId}", cancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, inaccessible.StatusCode);
    }

    [Fact]
    public async Task Stats_ServeTrimmedContractOverHttpAndRemovedRoutesReturnNotFound()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuthTestHost.CreateAsync();
        using var client = await host.LoginAsync(AuthTestHost.Username);
        var userId = await host.UserIdAsync(AuthTestHost.Username);
        await host.ExecuteAsync("""
            INSERT INTO registros (fechahora, totalsteam, totalcsfloat, totalbuff, userid) VALUES
            ('2025-08-01 12:00:00', 50, 30, 40, @userId),
            ('2026-08-01 12:00:00', 100, 80, 90, @userId),
            ('2026-08-25 12:00:00', 120, 100, 110, @userId),
            ('2026-09-01 12:00:00', 150, 120, NULL, @userId);
            """, new MySqlParameter("@userId", userId));
        var latestId = await host.ScalarAsync("SELECT MAX(registroid) FROM registros");

        var summary = await client.GetFromJsonAsync<JsonElement>("/stats/summary", cancellationToken);
        AssertKeys(summary, "invested", "profitLossIsApproximation", "distinctItems", "units", "registroCount", "lastRegistro", "bestMarkets",
            "markets", "changes");
        var summaryMarkets = summary.GetProperty("markets");
        Assert.Equal(["steam", "csfloat", "buff"], summaryMarkets.EnumerateObject().Select(property => property.Name));
        AssertKeys(summaryMarkets.GetProperty("steam"), "value", "profitLoss", "drawdown");
        Assert.Equal(JsonValueKind.Null, summaryMarkets.GetProperty("buff").GetProperty("value").ValueKind);
        Assert.Equal(JsonValueKind.Null, summary.GetProperty("invested").ValueKind);
        var changes = summary.GetProperty("changes");
        AssertKeys(changes, "7d", "30d", "1y");
        AssertKeys(changes.GetProperty("7d"), "markets");
        AssertKeys(changes.GetProperty("7d").GetProperty("markets"), "steam", "csfloat", "buff");
        Assert.Equal(30m, SteamChange(changes, "7d").GetProperty("absolute").GetDecimal());
        Assert.Equal(50m, SteamChange(changes, "30d").GetProperty("absolute").GetDecimal());
        AssertKeys(SteamChange(changes, "1y"), "absolute", "percent");
        Assert.Equal(200m, SteamChange(changes, "1y").GetProperty("percent").GetDecimal());
        Assert.Equal(JsonValueKind.Null, changes.GetProperty("7d").GetProperty("markets").GetProperty("buff").ValueKind);

        var ranged = await client.GetFromJsonAsync<JsonElement>("/stats/summary?from=2026-08-20&to=2026-09-01&market=steam", cancellationToken);
        Assert.Equal(2, ranged.GetProperty("registroCount").GetInt32());
        Assert.Equal(30m, SteamChange(ranged.GetProperty("changes"), "7d").GetProperty("absolute").GetDecimal());
        Assert.Equal(JsonValueKind.Null, ranged.GetProperty("changes").GetProperty("30d").ValueKind);

        var evolution = await client.GetFromJsonAsync<JsonElement>("/stats/evolution?from=2026-08-01&to=2026-08-31&market=steam", cancellationToken);
        AssertKeys(evolution, "points", "investedLine", "isApproximation");
        Assert.Equal(2, evolution.GetProperty("points").GetArrayLength());
        AssertKeys(evolution.GetProperty("points")[0], "registro", "values", "invested");
        Assert.Equal(JsonValueKind.Null, evolution.GetProperty("points")[0].GetProperty("invested").ValueKind);
        Assert.Equal(JsonValueKind.Null, evolution.GetProperty("investedLine").ValueKind);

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
    }

    [Fact]
    public async Task Stats_KeepSnapshotValuationsAndCostsAfterChangesToCurrentHoldings()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuthTestHost.CreateAsync(overrides: new() { ["MarketFees:BuffSellerFeePercent"] = "20" });
        using var client = await host.LoginAsync(AuthTestHost.Username);
        var userId = await host.UserIdAsync(AuthTestHost.Username);
        await host.ExecuteAsync("""
            INSERT INTO items (itemid, markethashname) VALUES (1, 'Chroma Case'), (2, 'Patch | Howl');
            INSERT INTO useritems (userid, itemid, cantidad, preciomediocompra)
            VALUES (@userId, 1, 5, 5), (@userId, 2, 2, NULL);
            INSERT INTO registros (registroid, userid, fechahora, totalbuff)
            VALUES (1, @userId, '2026-08-01 12:00:00', 50), (2, @userId, '2026-09-01 12:00:00', 91);
            INSERT INTO itemprecio (registroid, itemid, cantidad, preciomediocompra, preciobuff) VALUES
            (1, 1, 2, 3.50, 20), (1, 2, 1, NULL, 10), (2, 1, 3, 4.10, 25), (2, 2, 2, NULL, 8);
            """, new MySqlParameter("@userId", userId));

        var summary = Assert.IsType<StatsSummaryDto>(await client.GetFromJsonAsync<StatsSummaryDto>("/stats/summary?market=buff", cancellationToken));
        Assert.True(summary.ProfitLossIsApproximation);
        Assert.Equal(25m, summary.Invested);
        Assert.Equal(91m, summary.Markets["buff"].Value);
        Assert.Equal(100m, summary.Markets["buff"].ProfitLoss?.Absolute);

        var items = Assert.IsType<ItemsDto>(await client.GetFromJsonAsync<ItemsDto>("/stats/items", cancellationToken));
        Assert.True(items.IsApproximation);
        var priced = Assert.Single(items.Holdings.Items, row => row.ItemId == 1);
        Assert.Equal(6.25m, priced.Markets["buff"].BreakEven);
        Assert.Null(priced.Markets["csfloat"].Price);
        Assert.Null(priced.Markets["csfloat"].Value);
        var withoutCost = Assert.Single(items.Holdings.Items, row => row.ItemId == 2);
        Assert.Equal(16m, withoutCost.Markets["buff"].Value);
        Assert.Null(withoutCost.AveragePurchasePrice);
        Assert.Null(withoutCost.Invested);
        Assert.Null(withoutCost.Markets["buff"].ProfitLoss);
        Assert.Null(withoutCost.Markets["buff"].BreakEven);

        var before = Assert.IsType<EvolutionDto>(await client.GetFromJsonAsync<EvolutionDto>("/stats/evolution", cancellationToken));
        await host.ExecuteAsync("""
            UPDATE useritems SET cantidad = 100, preciomediocompra = 99 WHERE userid = @userId AND itemid = 1;
            DELETE FROM useritems WHERE userid = @userId AND itemid = 2;
            """, new MySqlParameter("@userId", userId));

        var after = Assert.IsType<EvolutionDto>(await client.GetFromJsonAsync<EvolutionDto>("/stats/evolution", cancellationToken));
        Assert.True(after.IsApproximation);
        Assert.Equal(25m, before.InvestedLine);
        Assert.Equal(9900m, after.InvestedLine);
        Assert.Equal([7m, 12.30m], after.Points.Select(point => point.Invested));
        Assert.Equal(before.Points.Select(point => point.Invested), after.Points.Select(point => point.Invested));

        var detail = Assert.IsType<RegistroDetailDto>(await client.GetFromJsonAsync<RegistroDetailDto>("/stats/registros/2?market=buff", cancellationToken));
        Assert.False(detail.IsApproximation);
        Assert.Equal(2, detail.Items.Count);
        var stored = Assert.Single(detail.Items, row => row.ItemId == 1);
        Assert.Equal(3, stored.Quantity);
        Assert.Equal(new PricedHoldingDto(25m, 75m), stored.Markets["buff"]);

        var history = Assert.IsType<ItemHistoryDto>(await client.GetFromJsonAsync<ItemHistoryDto>("/stats/items/2/history?market=buff", cancellationToken));
        Assert.False(history.IsApproximation);
        Assert.Equal(0, history.Quantity);
        Assert.Equal("Patch | Howl", history.Name);
        Assert.Equal([10m, 16m], history.History.Select(point => point.Markets["buff"].Value));

        var attribution = Assert.IsType<AttributionDto>(await client.GetFromJsonAsync<AttributionDto>("/stats/attribution?registroId=2&market=buff", cancellationToken));
        Assert.False(attribution.IsApproximation);
        Assert.Equal(35m, Assert.Single(attribution.Items, row => row.ItemId == 1).Markets["buff"]?.Value);
        Assert.Equal(0m, attribution.Markets["buff"].Residual);

        var composition = Assert.IsType<CompositionDto>(await client.GetFromJsonAsync<CompositionDto>("/stats/composition?market=buff", cancellationToken));
        Assert.False(composition.IsApproximation);
        Assert.Equal(91m, composition.Markets["buff"].Groups["type"].Sum(group => group.Value));
    }

    [Fact]
    public async Task Stats_OtherUserGetsNotFoundForForeignRegistrosAndNoForeignItemHistory()
    {
        const string otherUser = "otra.cuenta";
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AuthTestHost.CreateAsync();
        await host.AddUserAsync(otherUser);
        using var owner = await host.LoginAsync(AuthTestHost.Username);
        using var other = await host.LoginAsync(otherUser);
        await host.ExecuteAsync("""
            INSERT INTO items (itemid, markethashname) VALUES (1, 'Chroma Case');
            INSERT INTO registros (registroid, userid, fechahora, totalsteam) VALUES
            (1, @ownerId, '2026-08-01 12:00:00', 30), (2, @ownerId, '2026-09-01 12:00:00', 40), (3, @otherId, '2026-09-01 12:00:00', NULL);
            INSERT INTO itemprecio (registroid, itemid, cantidad, preciomediocompra, preciosteam) VALUES (1, 1, 3, 2, 10), (2, 1, 4, 2, 10);
            """, new MySqlParameter("@ownerId", await host.UserIdAsync(AuthTestHost.Username)),
            new MySqlParameter("@otherId", await host.UserIdAsync(otherUser)));

        foreach (var path in new[] { "/stats/registros/2", "/stats/attribution?registroId=2", "/stats/attribution?registroId=3&compareTo=1" })
        {
            using var response = await other.GetAsync(path, cancellationToken);
            await response.AssertProblemAsync(HttpStatusCode.NotFound, "registro_not_found");
        }

        var foreign = Assert.IsType<ItemHistoryDto>(await other.GetFromJsonAsync<ItemHistoryDto>("/stats/items/1/history", cancellationToken));
        Assert.Empty(foreign.History);
        Assert.Null(foreign.Name);
        Assert.Equal(0, foreign.Quantity);
        var own = Assert.IsType<ItemHistoryDto>(await owner.GetFromJsonAsync<ItemHistoryDto>("/stats/items/1/history", cancellationToken));
        Assert.Equal(2, own.History.Count);
        using var ownDetail = await owner.GetAsync("/stats/registros/2", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, ownDetail.StatusCode);
    }

    private static JsonElement SteamChange(JsonElement changes, string period) =>
        changes.GetProperty(period).GetProperty("markets").GetProperty("steam");

    private static void AssertKeys(JsonElement element, params string[] keys) =>
        Assert.Equal(keys.Order(StringComparer.Ordinal), element.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
}
