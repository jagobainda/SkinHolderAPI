using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SkinHolderAPI.Application.Stats;
using SkinHolderAPI.Controllers;
using SkinHolderAPI.DataService.Stats;
using SkinHolderAPI.DTOs.Stats;
using SkinHolderAPI.Utils;
using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace SkinHolderAPI.Tests.Stats;

public class StatsEndpointTests
{
    [Theory]
    [InlineData("stats/summary")]
    [InlineData("stats/evolution")]
    [InlineData("stats/attribution?registroId=100")]
    [InlineData("stats/items")]
    [InlineData("stats/items/1/history")]
    [InlineData("stats/movers")]
    [InlineData("stats/composition")]
    [InlineData("stats/activity")]
    [InlineData("stats/registros")]
    [InlineData("stats/registros/100")]
    public async Task Endpoints_RequireAuthenticationAndReturnJsonToOwner(string url)
    {
        await using var application = await CreateApplicationAsync(TestContext.Current.CancellationToken);
        using var client = application.GetTestClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        using var unauthorized = await client.GetAsync(url, cancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

        client.DefaultRequestHeaders.Add("X-Stats-Test-User", "42");
        using var authorized = await client.GetAsync(url, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, authorized.StatusCode);
        Assert.Equal("application/json", authorized.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("stats/summary?market=unknown")]
    [InlineData("stats/summary?market=gamerpay")]
    [InlineData("stats/registros/100?market=gamerpay")]
    [InlineData("stats/summary?market=")]
    [InlineData("stats/summary?from=2026-02-29")]
    [InlineData("stats/summary?from=2026-01-01T00:00:00")]
    [InlineData("stats/summary?from=01%2F02%2F2026")]
    [InlineData("stats/summary?from=")]
    [InlineData("stats/summary?from=2026-01-01&from=2026-02-01")]
    [InlineData("stats/summary?from=2026-01-01&to=2025-01-01")]
    [InlineData("stats/summary?from=2020-02-29&to=2025-03-01")]
    [InlineData("stats/activity?from=0001-01-01&to=0001-01-02")]
    [InlineData("stats/summary?from=1899-12-31&to=1900-01-01")]
    [InlineData("stats/activity?to=1899-12-31")]
    [InlineData("stats/items?from=2000-01-01")]
    [InlineData("stats/registros?page=0")]
    [InlineData("stats/items?pageSize=101")]
    [InlineData("stats/movers?period=lastWeek")]
    [InlineData("stats/movers?limit=0")]
    [InlineData("stats/items/0/history")]
    [InlineData("stats/registros/-1")]
    [InlineData("stats/attribution")]
    [InlineData("stats/attribution?registroId=100&compareTo=100")]
    public async Task Endpoints_ReturnValidationProblemForInvalidInput(string url)
    {
        await using var application = await CreateApplicationAsync(TestContext.Current.CancellationToken);
        using var client = application.GetTestClient();
        client.DefaultRequestHeaders.Add("X-Stats-Test-User", "42");
        var cancellationToken = TestContext.Current.CancellationToken;

        using var response = await client.GetAsync(url, cancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken);
        Assert.True(body.TryGetProperty("errors", out _));
        Assert.Equal("validation_failed", body.GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("stats/registros/100", "41")]
    [InlineData("stats/attribution?registroId=100", "41")]
    [InlineData("stats/registros/101", "42")]
    [InlineData("stats/attribution?registroId=100&compareTo=101", "42")]
    public async Task SnapshotDetails_ReturnNotFoundForInaccessibleIds(string url, string user)
    {
        await using var application = await CreateApplicationAsync(TestContext.Current.CancellationToken);
        using var client = application.GetTestClient();
        client.DefaultRequestHeaders.Add("X-Stats-Test-User", user);

        var cancellationToken = TestContext.Current.CancellationToken;
        using var response = await client.GetAsync(url, cancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken);
        Assert.Equal("registro_not_found", body.GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("steam", 100)]
    [InlineData("buff", 80)]
    public async Task Summary_UsesSubAndInclusiveMadridDateAndSelectedMarket(string market, int expected)
    {
        await using var application = await CreateApplicationAsync(TestContext.Current.CancellationToken);
        using var client = application.GetTestClient();
        client.DefaultRequestHeaders.Add("X-Stats-Test-User", "42");
        var cancellationToken = TestContext.Current.CancellationToken;

        var today = await client.GetFromJsonAsync<JsonElement>($"stats/summary?from=2026-06-05&to=2026-06-05&market={market}", cancellationToken);
        var afterSnapshot = await client.GetFromJsonAsync<JsonElement>("stats/summary?from=2026-06-06&to=2026-06-30", cancellationToken);
        var throughLeapYear = await client.GetFromJsonAsync<JsonElement>("stats/summary?from=2020-02-29&to=2025-02-28", cancellationToken);
        using var minimumDate = await client.GetAsync("stats/activity?from=1900-01-01&to=1900-01-02", cancellationToken);

        Assert.Equal(1, today.GetProperty("registroCount").GetInt32());
        Assert.Equal("2026-06-05T23:59:00+02:00", today.GetProperty("lastRegistro").GetProperty("date").GetString());
        var markets = today.GetProperty("markets");
        Assert.Equal(expected, markets.GetProperty(market).GetProperty("value").GetDecimal());
        Assert.Single(markets.EnumerateObject());
        Assert.Equal(0, afterSnapshot.GetProperty("registroCount").GetInt32());
        Assert.Equal(JsonValueKind.Null, afterSnapshot.GetProperty("lastRegistro").ValueKind);
        Assert.Equal(0, throughLeapYear.GetProperty("registroCount").GetInt32());
        Assert.Equal(HttpStatusCode.OK, minimumDate.StatusCode);
    }

    [Fact]
    public async Task OnlyTo_UsesTheOwnersEarliestSnapshotAndRejectsRangesOverFiveYears()
    {
        await using var application = await CreateApplicationAsync(TestContext.Current.CancellationToken);
        using var client = application.GetTestClient();
        client.DefaultRequestHeaders.Add("X-Stats-Test-User", "42");
        var cancellationToken = TestContext.Current.CancellationToken;

        var atLimit = await client.GetFromJsonAsync<JsonElement>("stats/summary?to=2031-06-05", cancellationToken);
        var beforeHistory = await client.GetFromJsonAsync<JsonElement>("stats/summary?to=2026-06-04", cancellationToken);
        using var overLimit = await client.GetAsync("stats/activity?to=2031-06-06", cancellationToken);

        Assert.Equal(1, atLimit.GetProperty("registroCount").GetInt32());
        Assert.Equal(0, beforeHistory.GetProperty("registroCount").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, overLimit.StatusCode);
        Assert.Equal("application/problem+json", overLimit.Content.Headers.ContentType?.MediaType);
        var problem = await overLimit.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken);
        Assert.True(problem.GetProperty("errors").TryGetProperty("To", out _));
        Assert.Equal("validation_failed", problem.GetProperty("code").GetString());
    }

    [Fact]
    public void OnlyFrom_UsesMadridTodayAsInclusiveEnd()
    {
        var today = DateOnly.FromDateTime(SpainTime.Now);
        var query = new StatsDateQuery { From = today.AddMonths(-1) };

        Assert.Equal((query.From, today), query.GetBounds());
    }

    private static async Task<WebApplication> CreateApplicationAsync(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseTestServer();
        builder.Services.AddControllers().AddApplicationPart(typeof(StatsController).Assembly);
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, StatsTestAuthentication>("test", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddOptions<MarketFees>().BindConfiguration(nameof(MarketFees)).Validate(fees => fees.IsValid()).ValidateOnStart();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<IStatsDataService, StatsDataStub>();
        builder.Services.AddScoped<IStatsLogic, StatsLogic>();

        var application = builder.Build();
        application.UseAuthentication();
        application.UseAuthorization();
        application.MapControllers();
        await application.StartAsync(cancellationToken);
        return application;
    }

    private sealed class StatsTestAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Stats-Test-User", out var user))
                return Task.FromResult(AuthenticateResult.NoResult());

            var identity = new ClaimsIdentity([new Claim("sub", user.ToString())], Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }

    private sealed class StatsDataStub : IStatsDataService
    {
        private static readonly RegistroRow Snapshot = new(100, new DateTime(2026, 6, 5, 23, 59, 0), new MarketAmounts(100, null, 80));

        public Task<List<RegistroRow>> GetRegistrosAsync(int userId, (DateOnly? From, DateOnly? To) bounds, CancellationToken cancellationToken) =>
            Task.FromResult(Find(userId, bounds) is { } row ? new List<RegistroRow> { row } : []);

        public Task<List<RegistroRow>> GetEvolutionRowsAsync(int userId, (DateOnly? From, DateOnly? To) bounds, CancellationToken cancellationToken) =>
            GetRegistrosAsync(userId, bounds, cancellationToken);

        public Task<List<SessionActivityRow>> GetSessionActivityAsync(int userId, (DateOnly? From, DateOnly? To) bounds,
            CancellationToken cancellationToken) => Task.FromResult<List<SessionActivityRow>>([]);

        public Task<RegistroRow?> GetLatestRegistroAsync(int userId, (DateOnly? From, DateOnly? To) bounds, CancellationToken cancellationToken) =>
            Task.FromResult(Find(userId, bounds));

        public Task<RegistroRow?> GetLatestAtOrBeforeAsync(int userId, (DateOnly? From, DateOnly? To) bounds, DateTime cutoff, CancellationToken cancellationToken) =>
            Task.FromResult(Snapshot.Date <= cutoff ? Find(userId, bounds) : null);

        public Task<DateTime?> GetFirstRegistroDateAsync(int userId, CancellationToken cancellationToken) =>
            Task.FromResult(Find(userId, default)?.Date);

        public Task<RegistroRow?> GetRegistroAsync(int userId, long registroId, CancellationToken cancellationToken) =>
            Task.FromResult(registroId == Snapshot.Id ? Find(userId, default) : null);

        public Task<RegistroRow?> GetPreviousRegistroAsync(int userId, RegistroRow registro, (DateOnly? From, DateOnly? To) bounds, CancellationToken cancellationToken) =>
            Task.FromResult<RegistroRow?>(null);

        public async Task<RegistroPage> GetRegistrosPageAsync(int userId, (DateOnly? From, DateOnly? To) bounds, int page, int pageSize, CancellationToken cancellationToken)
        {
            var rows = await GetRegistrosAsync(userId, bounds, cancellationToken);
            return new RegistroPage(rows.Count, rows, null);
        }

        public Task<List<HoldingRow>> GetHoldingsAsync(int userId, int? itemId, CancellationToken cancellationToken) =>
            Task.FromResult<List<HoldingRow>>([]);

        public Task<decimal?> GetCurrentInvestedAsync(int userId, CancellationToken cancellationToken) =>
            Task.FromResult<decimal?>(null);

        public Task<List<PriceRow>> GetPricesAsync(int userId, (DateOnly? From, DateOnly? To) bounds, long[]? registroIds, int[]? itemIds, CancellationToken cancellationToken) =>
            Task.FromResult<List<PriceRow>>([]);

        private static RegistroRow? Find(int userId, (DateOnly? From, DateOnly? To) bounds)
        {
            var day = DateOnly.FromDateTime(Snapshot.Date);
            return userId == 42 && !(day < bounds.From || day > bounds.To) ? Snapshot : null;
        }
    }
}
