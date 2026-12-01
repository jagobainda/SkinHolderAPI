using MapsterMapper;
using Microsoft.Extensions.Options;
using SkinHolderAPI.Application.Shared;
using SkinHolderAPI.DataService.Stats;
using SkinHolderAPI.DTOs.Stats;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.Application.Stats;

public interface IStatsLogic
{
    public Task<bool> ExceedsHistoricalRangeAsync(int userId, DateOnly to, CancellationToken cancellationToken);
    public Task<StatsSummaryDto> GetSummaryAsync(int userId, StatsQuery query, CancellationToken cancellationToken);
    public Task<EvolutionDto> GetEvolutionAsync(int userId, StatsEvolutionQuery query, CancellationToken cancellationToken);
    public Task<AttributionDto?> GetAttributionAsync(int userId, long registroId, long? compareTo, string market, CancellationToken cancellationToken);
    public Task<MarketsDto> GetMarketsAsync(int userId, StatsQuery query, CancellationToken cancellationToken);
    public Task<ItemsDto> GetItemsAsync(int userId, StatsPageQuery query, CancellationToken cancellationToken);
    public Task<ItemHistoryDto> GetItemHistoryAsync(int userId, int itemId, StatsQuery query, CancellationToken cancellationToken);
    public Task<MoversDto> GetMoversAsync(int userId, StatsMoversQuery query, CancellationToken cancellationToken);
    public Task<CompositionDto> GetCompositionAsync(int userId, StatsQuery query, CancellationToken cancellationToken);
    public Task<ActivityDto> GetActivityAsync(int userId, StatsDateQuery query, CancellationToken cancellationToken);
    public Task<PageDto<RegistroStatsDto>> GetRegistrosAsync(int userId, StatsPageQuery query, CancellationToken cancellationToken);
    public Task<RegistroDetailDto?> GetRegistroAsync(int userId, long registroId, string market, CancellationToken cancellationToken);
}

public partial class StatsLogic(IStatsDataService statsDataService, IOptions<MarketFees> marketFees, IMapper mapper, IConfiguration config,
    ILogger<StatsLogic> logger, TimeProvider clock)
    : BaseLogic(mapper, config, logger), IStatsLogic
{
    private static readonly string[] Granularities = ["day", "week", "month"];

    public async Task<bool> ExceedsHistoricalRangeAsync(int userId, DateOnly to, CancellationToken cancellationToken) =>
        await statsDataService.GetFirstRegistroDateAsync(userId, cancellationToken) is { } first &&
        StatsDateQuery.ExceedsMaximumRange(DateOnly.FromDateTime(first), to);

    public async Task<StatsSummaryDto> GetSummaryAsync(int userId, StatsQuery query, CancellationToken cancellationToken)
    {
        var rows = await statsDataService.GetRegistrosAsync(userId, query.GetBounds(), cancellationToken);
        var holdings = await statsDataService.GetHoldingsTotalsAsync(userId, cancellationToken);
        var latest = rows.LastOrDefault();
        var markets = StatsMarkets.Select(query.Market);
        var values = StatsMarkets.Map(markets, market =>
        {
            var value = latest?.Totals.Price(market);
            var (maximum, minimum) = StatsSeries.Extremes(rows.Select(row => (row.Point(), row.Totals.Price(market))));
            return new PortfolioMarketDto(value, StatsSeries.Change(value, holdings.Invested), maximum, minimum, StatsSeries.Change(value, maximum?.Value));
        });

        var best = values.Values.Max(market => market.Value);
        var bestMarkets = markets.Where(market => best.HasValue && values[market].Value == best).ToArray();
        var changes = StatsSeries.Baselines(rows).ToDictionary(
            entry => entry.Key, entry => latest == null ? null : StatsSeries.PortfolioChange(latest, entry.Value, markets));

        return new StatsSummaryDto(holdings.Invested, true, holdings.DistinctItems, holdings.Units, rows.Count,
            rows.FirstOrDefault()?.Point(), latest?.Point(), bestMarkets, values, changes);
    }

    public async Task<EvolutionDto> GetEvolutionAsync(int userId, StatsEvolutionQuery query, CancellationToken cancellationToken)
    {
        var rows = await statsDataService.GetRegistrosAsync(userId, query.GetBounds(), cancellationToken);
        var holdings = await statsDataService.GetHoldingsTotalsAsync(userId, cancellationToken);
        var markets = StatsMarkets.Select(query.Market);
        var closes = Granularities.ToDictionary(granularity => granularity, granularity => StatsSeries.PeriodCloses(rows, granularity));

        EvolutionPointDto Point(RegistroRow row, DateTimeOffset? start) =>
            new(row.Point(), start, StatsMarkets.Map(markets, row.Totals.Price));

        var points = query.Granularity == null
            ? rows.Select(row => Point(row, null)).ToArray()
            : closes[query.Granularity].Select(period => Point(period.Close, StatsSeries.Midnight(period.Start))).ToArray();
        var displayed = query.Granularity == null ? null : points.Select(point => point.Registro.RegistroId).ToHashSet();
        var performance = StatsMarkets.Map(markets, market =>
        {
            var (drawdown, maximum) = StatsPerformance.Drawdown(rows, market, displayed);
            var periods = closes.ToDictionary(entry => entry.Key, entry => StatsPerformance.ByPeriod(entry.Value, entry.Key, market));
            return new MarketPerformanceDto(drawdown, maximum, periods);
        });

        return new EvolutionDto(points, holdings.Invested, true, performance);
    }

    public async Task<AttributionDto?> GetAttributionAsync(int userId, long registroId, long? compareTo, string market, CancellationToken cancellationToken)
    {
        var registro = await statsDataService.GetRegistroAsync(userId, registroId, cancellationToken);
        if (registro == null) return null;

        var baseline = compareTo.HasValue
            ? await statsDataService.GetRegistroAsync(userId, compareTo.Value, cancellationToken)
            : await statsDataService.GetPreviousRegistroAsync(userId, registro, default, cancellationToken);
        if (compareTo.HasValue && baseline == null) return null;

        var markets = StatsMarkets.Select(market);
        if (baseline == null)
            return StatsComparisons.Attribution(registro, null, new Dictionary<int, PriceRow>(), new Dictionary<int, PriceRow>(), new Dictionary<int, long>(), markets);

        var prices = await statsDataService.GetPricesAsync(userId, default, [registro.Id, baseline.Id], null, cancellationToken);
        var quantities = await GetQuantitiesAsync(userId, cancellationToken);
        var byRegistro = prices.ToLookup(row => row.RegistroId);
        return StatsComparisons.Attribution(registro, baseline, StatsHoldings.PricesByItem(byRegistro[registro.Id]),
            StatsHoldings.PricesByItem(byRegistro[baseline.Id]), quantities, markets);
    }

    public async Task<MarketsDto> GetMarketsAsync(int userId, StatsQuery query, CancellationToken cancellationToken)
    {
        var markets = StatsMarkets.Select(query.Market);
        var bounds = query.GetBounds();
        var rows = markets.Count > 1 ? await statsDataService.GetRegistrosAsync(userId, bounds, cancellationToken) : [];
        var latest = markets.Count > 1 ? rows.LastOrDefault() : await statsDataService.GetLatestRegistroAsync(userId, bounds, cancellationToken);
        var holdings = await GetPositionsAsync(userId, cancellationToken);
        var prices = await GetLatestPricesAsync(userId, latest, cancellationToken);
        var (winners, comparableItems, tiedItems, topSpreads) = StatsComparisons.MarketRanks(prices.Values, markets);

        return new MarketsDto(latest?.Point(),
            rows.Select(row => new MarketComparisonPointDto(row.Point(), StatsComparisons.Comparisons(row.Totals, markets))).ToArray(),
            winners, comparableItems, tiedItems, topSpreads, true,
            StatsMarkets.Map(markets, market => StatsComparisons.Liquidation(holdings, prices, market, marketFees.Value)));
    }

    public async Task<ActivityDto> GetActivityAsync(int userId, StatsDateQuery query, CancellationToken cancellationToken)
    {
        var bounds = query.GetBounds();
        var registros = await statsDataService.GetRegistrosAsync(userId, bounds, cancellationToken);
        var sessions = await statsDataService.GetSessionActivityAsync(userId, bounds, cancellationToken);
        return StatsActivity.Build(registros, sessions, clock.UtcNow());
    }

    public async Task<PageDto<RegistroStatsDto>> GetRegistrosAsync(int userId, StatsPageQuery query, CancellationToken cancellationToken)
    {
        var page = await statsDataService.GetRegistrosPageAsync(userId, query.GetBounds(), query.Page, query.PageSize, cancellationToken);
        var markets = StatsMarkets.Select(query.Market);
        var rows = page.Rows.Select((row, index) =>
        {
            var previous = index < page.Rows.Count - 1 ? page.Rows[index + 1] : page.Previous;
            return new RegistroStatsDto(row.Point(), StatsMarkets.Map(markets, row.Totals.Price), StatsSeries.PortfolioChange(row, previous, markets));
        }).ToArray();

        return new PageDto<RegistroStatsDto>(query.Page, query.PageSize, page.TotalCount, rows);
    }

    public async Task<RegistroDetailDto?> GetRegistroAsync(int userId, long registroId, string market, CancellationToken cancellationToken)
    {
        var registro = await statsDataService.GetRegistroAsync(userId, registroId, cancellationToken);
        if (registro == null) return null;

        var prices = await GetLatestPricesAsync(userId, registro, cancellationToken);
        var quantities = await GetQuantitiesAsync(userId, cancellationToken);
        var markets = StatsMarkets.Select(market);
        var items = prices.Values.OrderBy(row => row.ItemId).Select(row =>
        {
            var quantity = quantities.GetValueOrDefault(row.ItemId);
            return new RegistroStatsItemDto(row.ItemId, row.Name, quantity, StatsMarkets.Map(markets, key => StatsHoldings.PricedHolding(row, quantity, key)));
        }).ToArray();

        return new RegistroDetailDto(registro.Point(), StatsMarkets.Map(markets, registro.Totals.Price), true, items);
    }

    private async Task<HoldingPosition[]> GetPositionsAsync(int userId, CancellationToken cancellationToken) =>
        StatsHoldings.Positions(await statsDataService.GetHoldingsAsync(userId, null, cancellationToken));

    private async Task<Dictionary<int, long>> GetQuantitiesAsync(int userId, CancellationToken cancellationToken) =>
        (await GetPositionsAsync(userId, cancellationToken)).ToDictionary(row => row.ItemId, row => row.Quantity);

    private async Task<Dictionary<int, PriceRow>> GetLatestPricesAsync(int userId, RegistroRow? registro, CancellationToken cancellationToken) =>
        registro == null ? [] : StatsHoldings.PricesByItem(await statsDataService.GetPricesAsync(userId, default, [registro.Id], null, cancellationToken));

    private Task<RegistroRow?> GetPeriodBaselineAsync(
        int userId, (DateOnly? From, DateOnly? To) bounds, RegistroRow? latest, string period, CancellationToken cancellationToken) =>
        latest == null ? Task.FromResult<RegistroRow?>(null)
            : statsDataService.GetLatestAtOrBeforeAsync(userId, bounds, StatsSeries.PeriodCutoff(latest.Date, period), cancellationToken);
}
