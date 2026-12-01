using MapsterMapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SkinHolderAPI.Application.Stats;
using SkinHolderAPI.DataService.Stats;
using SkinHolderAPI.DTOs.Stats;

namespace SkinHolderAPI.Tests.Stats;

public class StatsLogicTests
{
    [Fact]
    public async Task Items_PageCurrentHoldingsAndUseOnlyTheSelectedSnapshotsAndItemExtrema()
    {
        var data = new PortfolioStub();
        var logic = CreateLogic(data);
        var query = new StatsPageQuery { Market = "steam", To = new DateOnly(2024, 6, 10), PageSize = 1 };
        var cancellationToken = TestContext.Current.CancellationToken;

        var first = await logic.GetItemsAsync(42, query, cancellationToken);
        query.Page = 2;
        var second = await logic.GetItemsAsync(42, query, cancellationToken);

        var firstHolding = Assert.Single(first.Holdings.Items);
        Assert.Equal(1, firstHolding.ItemId);
        Assert.Equal(3, firstHolding.Quantity);
        Assert.Equal(100m, firstHolding.Invested);
        Assert.Equal(2, second.Holdings.TotalCount);
        Assert.Equal(2, second.Holdings.Page);
        var holding = Assert.Single(second.Holdings.Items);
        Assert.Equal(2, holding.ItemId);
        var steam = holding.Markets["steam"];
        Assert.Equal(25m, steam.WeightPercent);
        Assert.Equal(new ChangeDto(5m, 5m / 45m * 100m), steam.Changes["previous"]);
        Assert.Equal(-10m, steam.Changes["7d"]?.Absolute);
        Assert.Equal(20m, steam.Changes["30d"]?.Absolute);
        Assert.Equal(5, second.Baselines["previous"]?.RegistroId);
        Assert.Equal(4, second.Baselines["7d"]?.RegistroId);
        Assert.Equal(new DateTimeOffset(2024, 6, 3, 12, 0, 0, TimeSpan.FromHours(2)), second.Baselines["7d"]?.Date);
        Assert.Equal(3, second.Baselines["30d"]?.RegistroId);
        Assert.Equal(60m, steam.MaximumPrice?.Value);
        Assert.Equal(4, steam.MaximumPrice?.Registro.RegistroId);
        Assert.Equal(30m, steam.MinimumPrice?.Value);
        Assert.Equal(3, steam.MinimumPrice?.Registro.RegistroId);
        Assert.Equal(first.Positions["steam"], second.Positions["steam"]);
        Assert.Equal(new PositionGroupDto(1, 150m, 50m), second.Positions["steam"].Profit);
        Assert.Equal(new PositionGroupDto(1, 50m, -5m), second.Positions["steam"].Loss);
        Assert.Collection(data.PriceRequests,
            request => AssertPriceRequest(request, [6L], null),
            request => AssertPriceRequest(request, [5L, 4L, 3L], [1]),
            request => AssertPriceRequest(request, [6L], null),
            request => AssertPriceRequest(request, [5L, 4L, 3L], [2]));
        Assert.Collection(data.ExtremaRequests, ids => Assert.Equal([1], ids), ids => Assert.Equal([2], ids));
    }

    [Fact]
    public async Task SummaryAndMovers_ReportTheBaselineRelativeToTheMostRecentSnapshot()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var summary = await CreateLogic(new PortfolioStub(allowHistory: true)).GetSummaryAsync(
            42, new StatsQuery { To = new DateOnly(2024, 6, 10) }, cancellationToken);
        var movers = await CreateLogic(new PortfolioStub()).GetMoversAsync(
            42, new StatsMoversQuery { Market = "steam", Period = "7d" }, cancellationToken);
        var dailyMovers = await CreateLogic(new PortfolioStub()).GetMoversAsync(
            42, new StatsMoversQuery { Market = "steam", Period = "1d" }, cancellationToken);

        Assert.Equal(6, summary.LastRegistro?.RegistroId);
        Assert.Equal(4, summary.Changes["7d"]?.Baseline.RegistroId);
        Assert.Equal(3, summary.Changes["30d"]?.Baseline.RegistroId);
        Assert.Equal(2, summary.Changes["90d"]?.Baseline.RegistroId);
        Assert.Equal(1, summary.Changes["1y"]?.Baseline.RegistroId);
        Assert.Equal(6, movers.Registro?.RegistroId);
        Assert.Equal(summary.Changes["7d"]?.Baseline, movers.Baseline);
        Assert.Equal(4, dailyMovers.Baseline?.RegistroId);
        Assert.Equal(1, Assert.Single(movers.Markets["steam"].RisersByValue).ItemId);
        Assert.Equal(2, Assert.Single(movers.Markets["steam"].FallersByValue).ItemId);
    }

    [Fact]
    public async Task Markets_RankSoldItemsAndSkipHistoryForOneMarket()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var all = await CreateLogic(new PortfolioStub(allowHistory: true)).GetMarketsAsync(42, new StatsQuery(), cancellationToken);
        var single = await CreateLogic(new PortfolioStub()).GetMarketsAsync(42, new StatsQuery { Market = "csfloat" }, cancellationToken);

        Assert.Equal(3, all.ComparableItems);
        Assert.Equal(1, all.Winners["csfloat"]);
        Assert.Equal(3, all.TopSpreads[0].ItemId);
        Assert.Equal(480m, all.TopSpreads[0].Spread);
        Assert.Equal(6, all.History.Count);
        Assert.Equal(all.Registro, single.Registro);
        Assert.Empty(single.History);
        Assert.Empty(single.TopSpreads);
        Assert.Equal(120m, single.Liquidation["csfloat"].GrossPricedValue);
        Assert.Equal(3, single.Liquidation["csfloat"].PricedUnits);
    }

    private static StatsLogic CreateLogic(PortfolioStub data) =>
        new(data, Options.Create(new MarketFees()), new Mapper(), new ConfigurationBuilder().Build(), NullLogger<StatsLogic>.Instance, TimeProvider.System);

    private static void AssertPriceRequest((long[] Registros, int[]? Items) request, long[] registros, int[]? items)
    {
        Assert.Equal(registros, request.Registros);
        Assert.Equal(items, request.Items);
    }

    private sealed class PortfolioStub(bool allowHistory = false) : IStatsDataService
    {
        public Task<List<SessionActivityRow>> GetSessionActivityAsync(int userId, (DateOnly? From, DateOnly? To) bounds,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        private static readonly RegistroRow[] Registros =
        [
            Registro(1, new DateTime(2023, 6, 10, 12, 0, 0), 50m),
            Registro(2, new DateTime(2024, 3, 10, 12, 0, 0), 100m),
            Registro(3, new DateTime(2024, 5, 11, 12, 0, 0), 120m),
            Registro(4, new DateTime(2024, 6, 3, 12, 0, 0), 180m),
            Registro(5, new DateTime(2024, 6, 9, 18, 0, 0), 195m),
            Registro(6, new DateTime(2024, 6, 10, 12, 0, 0), 200m)
        ];

        private static readonly PriceRow[] Prices =
        [
            Price(3, 1, 38m), Price(3, 2, 30m),
            Price(4, 1, 40m), Price(4, 2, 60m),
            Price(5, 1, 45m), Price(5, 2, 45m),
            Price(6, 1, 50m, csFloat: 40m), Price(6, 2, 50m, gamerPay: 55m), Price(6, 3, 20m, csFloat: 500m)
        ];

        public List<(long[] Registros, int[]? Items)> PriceRequests { get; } = [];
        public List<int[]> ExtremaRequests { get; } = [];

        public Task<List<RegistroRow>> GetRegistrosAsync(int userId, (DateOnly? From, DateOnly? To) bounds, CancellationToken cancellationToken)
        {
            Assert.True(allowHistory, "This operation must use bounded snapshot queries.");
            return Task.FromResult(Within(userId, bounds).ToList());
        }

        public Task<RegistroRow?> GetLatestRegistroAsync(int userId, (DateOnly? From, DateOnly? To) bounds, CancellationToken cancellationToken) =>
            Task.FromResult(Within(userId, bounds).LastOrDefault());

        public Task<RegistroRow?> GetLatestAtOrBeforeAsync(int userId, (DateOnly? From, DateOnly? To) bounds, DateTime cutoff, CancellationToken cancellationToken) =>
            Task.FromResult(Within(userId, bounds).LastOrDefault(registro => registro.Date <= cutoff));

        public Task<RegistroRow?> GetPreviousRegistroAsync(int userId, RegistroRow registro, (DateOnly? From, DateOnly? To) bounds, CancellationToken cancellationToken) =>
            Task.FromResult(Within(userId, bounds).LastOrDefault(row => row.Id < registro.Id));

        public Task<DateTime?> GetFirstRegistroDateAsync(int userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RegistroRow?> GetRegistroAsync(int userId, long registroId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RegistroPage> GetRegistrosPageAsync(int userId, (DateOnly? From, DateOnly? To) bounds, int page, int pageSize, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<List<HoldingRow>> GetHoldingsAsync(int userId, int? itemId, CancellationToken cancellationToken)
        {
            Assert.Equal(42, userId);
            Assert.Null(itemId);
            return Task.FromResult<List<HoldingRow>>([new(2, "Two", 1, 55m), new(1, "One", 2, 30m), new(1, "One", 1, 40m)]);
        }

        public Task<HoldingsTotals> GetHoldingsTotalsAsync(int userId, CancellationToken cancellationToken)
        {
            Assert.Equal(42, userId);
            return Task.FromResult(new HoldingsTotals(2, 4, 155m));
        }

        public Task<List<PriceRow>> GetPricesAsync(int userId, (DateOnly? From, DateOnly? To) bounds, long[]? registroIds, int[]? itemIds, CancellationToken cancellationToken)
        {
            Assert.Equal(42, userId);
            Assert.NotNull(registroIds);
            PriceRequests.Add((registroIds, itemIds));
            return Task.FromResult(Prices.Where(row => registroIds.Contains(row.RegistroId) && (itemIds == null || itemIds.Contains(row.ItemId))).ToList());
        }

        public Task<List<PriceExtremesRow>> GetPriceExtremesAsync(int userId, (DateOnly? From, DateOnly? To) bounds, int[] itemIds, IReadOnlyList<string> markets, CancellationToken cancellationToken)
        {
            Assert.Equal(42, userId);
            Assert.Equal(new DateOnly(2024, 6, 10), bounds.To);
            Assert.Equal("steam", Assert.Single(markets));
            ExtremaRequests.Add(itemIds);
            return Task.FromResult(itemIds.Select<int, PriceExtremesRow>(id => id == 1
                ? new(1, "steam", 50m, 6, Registros[5].Date, 38m, 3, Registros[2].Date)
                : new(2, "steam", 60m, 4, Registros[3].Date, 30m, 3, Registros[2].Date)).ToList());
        }

        private static IEnumerable<RegistroRow> Within(int userId, (DateOnly? From, DateOnly? To) bounds)
        {
            Assert.Equal(42, userId);
            return Registros.Where(row =>
            {
                var day = DateOnly.FromDateTime(row.Date);
                return !(day < bounds.From || day > bounds.To);
            });
        }

        private static RegistroRow Registro(long id, DateTime date, decimal steam) => new(id, date, new MarketAmounts(steam, 0, 0));

        private static PriceRow Price(int registroId, int itemId, decimal steam, decimal gamerPay = 0, decimal csFloat = 0) =>
            new(registroId * 10 + itemId, itemId, $"Item {itemId}", registroId, Registros[registroId - 1].Date, new MarketAmounts(steam, gamerPay, csFloat));
    }
}
