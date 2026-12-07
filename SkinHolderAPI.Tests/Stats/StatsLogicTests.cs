using Microsoft.Extensions.Options;
using SkinHolderAPI.Application.Stats;
using SkinHolderAPI.DataService.Stats;
using SkinHolderAPI.DTOs.Stats;

namespace SkinHolderAPI.Tests.Stats;

public class StatsLogicTests
{
    [Fact]
    public async Task Items_PageCurrentHoldingsAndUseOnlyTheSelectedSnapshots()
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
        Assert.Equal(99.75m, firstHolding.Invested);
        Assert.Equal(2, second.Holdings.TotalCount);
        Assert.Equal(2, second.Holdings.Page);
        var holding = Assert.Single(second.Holdings.Items);
        Assert.Equal(2, holding.ItemId);
        var steam = holding.Markets["steam"];
        Assert.Equal(["7d", "30d"], steam.Changes.Keys);
        Assert.Equal(150m, steam.Value);
        Assert.Equal(new ChangeDto(30m, 25m), steam.Changes["7d"]);
        Assert.Equal(120m, steam.Changes["30d"]?.Absolute);
        Assert.Equal(["7d", "30d"], second.Baselines.Keys);
        Assert.Equal(4, second.Baselines["7d"]?.RegistroId);
        Assert.Equal(new DateTimeOffset(2024, 6, 3, 12, 0, 0, TimeSpan.FromHours(2)), second.Baselines["7d"]?.Date);
        Assert.Equal(3, second.Baselines["30d"]?.RegistroId);
        Assert.Equal(-5m, steam.ProfitLoss?.Absolute);
        Assert.Collection(data.PriceRequests,
            request => AssertPriceRequest(request, [6L], [1]),
            request => AssertPriceRequest(request, [4L, 3L], [1]),
            request => AssertPriceRequest(request, [6L], [2]),
            request => AssertPriceRequest(request, [4L, 3L], [2]));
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
        Assert.Equal(["7d", "30d", "1y"], summary.Changes.Keys);
        Assert.Equal(new ChangeDto(20m, 20m / 180m * 100m), summary.Changes["7d"]?.Markets["steam"]);
        Assert.Equal(80m, summary.Changes["30d"]?.Markets["steam"]?.Absolute);
        Assert.Equal(150m, summary.Changes["1y"]?.Markets["steam"]?.Absolute);
        Assert.Equal(new ChangeDto(0m, 0m), summary.Markets["steam"].Drawdown);
        Assert.Equal(6, movers.Registro?.RegistroId);
        Assert.Equal(4, movers.Baseline?.RegistroId);
        Assert.Equal(4, dailyMovers.Baseline?.RegistroId);
        Assert.Equal(1, Assert.Single(movers.Markets["steam"].RisersByPercent).ItemId);
        Assert.Equal(2, Assert.Single(movers.Markets["steam"].FallersByPercent).ItemId);
    }

    [Fact]
    public async Task Summary_DrawdownComparesTheLatestTotalWithThePeakOfTheRange()
    {
        RegistroRow[] history =
        [
            new(1, new DateTime(2024, 6, 1, 12, 0, 0), new MarketAmounts(100m, null, 50m)),
            new(2, new DateTime(2024, 6, 2, 12, 0, 0), new MarketAmounts(200m, null, 80m)),
            new(3, new DateTime(2024, 6, 3, 12, 0, 0), new MarketAmounts(150m, null, null))
        ];

        var summary = await CreateLogic(new PortfolioStub(allowHistory: true, history)).GetSummaryAsync(
            42, new StatsQuery(), TestContext.Current.CancellationToken);

        Assert.Equal(new ChangeDto(-50m, -25m), summary.Markets["steam"].Drawdown);
        Assert.Null(summary.Markets["buff"].Value);
        Assert.Null(summary.Markets["buff"].Drawdown);
    }

    private static StatsLogic CreateLogic(PortfolioStub data) =>
        new(data, Options.Create(new MarketFees()), TimeProvider.System);

    private static void AssertPriceRequest((long[] Registros, int[]? Items) request, long[] registros, int[]? items)
    {
        Assert.Equal(registros, request.Registros);
        Assert.Equal(items, request.Items);
    }

    private sealed class PortfolioStub(bool allowHistory = false, RegistroRow[]? history = null) : IStatsDataService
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
            Price(4, 1, 40m), Price(4, 2, 60m, quantity: 2),
            Price(5, 1, 45m), Price(5, 2, 45m),
            Price(6, 1, 50m, csFloat: 40m), Price(6, 2, 50m, quantity: 3, buff: 55m), Price(6, 3, 20m, csFloat: 500m)
        ];

        public List<(long[] Registros, int[]? Items)> PriceRequests { get; } = [];

        public Task<List<RegistroRow>> GetRegistrosAsync(int userId, (DateOnly? From, DateOnly? To) bounds, CancellationToken cancellationToken)
        {
            Assert.True(allowHistory, "This operation must use bounded snapshot queries.");
            return Task.FromResult(Within(userId, bounds).ToList());
        }

        public Task<List<RegistroRow>> GetEvolutionRowsAsync(int userId, (DateOnly? From, DateOnly? To) bounds, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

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
            return Task.FromResult<List<HoldingRow>>([new(2, "Two", 1, 55m), new(1, "One", 3, 33.25m)]);
        }

        public Task<decimal?> GetCurrentInvestedAsync(int userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<List<PriceRow>> GetPricesAsync(int userId, (DateOnly? From, DateOnly? To) bounds, long[]? registroIds, int[]? itemIds, CancellationToken cancellationToken)
        {
            Assert.Equal(42, userId);
            Assert.NotNull(registroIds);
            PriceRequests.Add((registroIds, itemIds));
            return Task.FromResult(Prices.Where(row => registroIds.Contains(row.RegistroId) && (itemIds == null || itemIds.Contains(row.ItemId))).ToList());
        }

        private IEnumerable<RegistroRow> Within(int userId, (DateOnly? From, DateOnly? To) bounds)
        {
            Assert.Equal(42, userId);
            return (history ?? Registros).Where(row =>
            {
                var day = DateOnly.FromDateTime(row.Date);
                return !(day < bounds.From || day > bounds.To);
            });
        }

        private static RegistroRow Registro(long id, DateTime date, decimal steam) => new(id, date, new MarketAmounts(steam, null, null));

        private static PriceRow Price(int registroId, int itemId, decimal steam, int quantity = 1, decimal? csFloat = null, decimal? buff = null) =>
            new(registroId * 10 + itemId, itemId, $"Item {itemId}", registroId, Registros[registroId - 1].Date, quantity, new MarketAmounts(steam, csFloat, buff));
    }
}
