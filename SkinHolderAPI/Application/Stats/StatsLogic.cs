using Microsoft.Extensions.Options;
using SkinHolderAPI.DataService.Stats;
using SkinHolderAPI.DTOs.Stats;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.Application.Stats;

public interface IStatsLogic
{
    public Task<bool> ExceedsHistoricalRangeAsync(int userId, DateOnly to, CancellationToken cancellationToken);
    public Task<StatsSummaryDto> GetSummaryAsync(int userId, StatsQuery query, CancellationToken cancellationToken);
    public Task<EvolutionDto> GetEvolutionAsync(int userId, StatsQuery query, CancellationToken cancellationToken);
    public Task<AttributionDto?> GetAttributionAsync(int userId, long registroId, long? compareTo, string market, CancellationToken cancellationToken);
    public Task<ItemsDto> GetItemsAsync(int userId, StatsPageQuery query, CancellationToken cancellationToken);
    public Task<ItemHistoryDto> GetItemHistoryAsync(int userId, int itemId, StatsQuery query, CancellationToken cancellationToken);
    public Task<MoversDto> GetMoversAsync(int userId, StatsMoversQuery query, CancellationToken cancellationToken);
    public Task<CompositionDto> GetCompositionAsync(int userId, StatsQuery query, CancellationToken cancellationToken);
    public Task<ActivityDto> GetActivityAsync(int userId, StatsDateQuery query, CancellationToken cancellationToken);
    public Task<PageDto<RegistroStatsDto>> GetRegistrosAsync(int userId, StatsPageQuery query, CancellationToken cancellationToken);
    public Task<RegistroDetailDto?> GetRegistroAsync(int userId, long registroId, string market, CancellationToken cancellationToken);
}

public partial class StatsLogic(IStatsDataService statsDataService, IOptions<MarketFees> marketFees, TimeProvider clock) : IStatsLogic
{
    public async Task<bool> ExceedsHistoricalRangeAsync(int userId, DateOnly to, CancellationToken cancellationToken) =>
        await statsDataService.GetFirstRegistroDateAsync(userId, cancellationToken) is { } first &&
        StatsDateQuery.ExceedsMaximumRange(DateOnly.FromDateTime(first), to);

    public async Task<StatsSummaryDto> GetSummaryAsync(int userId, StatsQuery query, CancellationToken cancellationToken)
    {
        var rows = await statsDataService.GetRegistrosAsync(userId, query.GetBounds(), cancellationToken);
        var holdings = await statsDataService.GetHoldingsAsync(userId, null, cancellationToken);
        var latest = rows.LastOrDefault();
        var prices = await GetLatestPricesAsync(userId, latest, null, cancellationToken);
        var markets = StatsMarkets.Select(query.Market);
        var values = StatsMarkets.Map(markets, market =>
        {
            var value = latest?.Totals.Price(market);
            var maximum = rows.Max(row => row.Totals.Price(market));
            return new PortfolioMarketDto(value, StatsHoldings.ProfitLoss(holdings, prices, market), StatsSeries.Change(value, maximum));
        });

        var best = values.Values.Max(market => market.Value);
        var bestMarkets = markets.Where(market => best.HasValue && values[market].Value == best).ToArray();
        var changes = StatsSeries.Baselines(rows).ToDictionary(
            entry => entry.Key, entry => latest == null || entry.Value == null ? null : new PortfolioChangeDto(StatsSeries.MarketChanges(latest, entry.Value, markets)));

        return new StatsSummaryDto(StatsHoldings.SumAvailable(holdings.Select(row => row.Invested)), true, holdings.Count,
            holdings.Sum(row => (long)row.Quantity), rows.Count, latest?.Point(), bestMarkets, values, changes);
    }

    public async Task<EvolutionDto> GetEvolutionAsync(int userId, StatsQuery query, CancellationToken cancellationToken)
    {
        var rows = await statsDataService.GetEvolutionRowsAsync(userId, query.GetBounds(), cancellationToken);
        var currentInvested = await statsDataService.GetCurrentInvestedAsync(userId, cancellationToken);
        var markets = StatsMarkets.Select(query.Market);
        var points = rows.Select(row => new EvolutionPointDto(row.Point(), StatsMarkets.Map(markets, row.Totals.Price), row.Invested)).ToArray();

        return new EvolutionDto(points, currentInvested, true);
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
            return StatsComparisons.Attribution(registro, null, new Dictionary<int, PriceRow>(), new Dictionary<int, PriceRow>(), markets);

        var prices = await statsDataService.GetPricesAsync(userId, default, [registro.Id, baseline.Id], null, cancellationToken);
        var byRegistro = prices.ToLookup(row => row.RegistroId);
        return StatsComparisons.Attribution(registro, baseline, StatsHoldings.PricesByItem(byRegistro[registro.Id]),
            StatsHoldings.PricesByItem(byRegistro[baseline.Id]), markets);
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
            return new RegistroStatsDto(row.Point(), StatsMarkets.Map(markets, row.Totals.Price),
                previous == null ? null : new RegistroChangeDto(previous.Point(), StatsSeries.MarketChanges(row, previous, markets)));
        }).ToArray();

        return new PageDto<RegistroStatsDto>(query.Page, query.PageSize, page.TotalCount, rows);
    }

    public async Task<RegistroDetailDto?> GetRegistroAsync(int userId, long registroId, string market, CancellationToken cancellationToken)
    {
        var registro = await statsDataService.GetRegistroAsync(userId, registroId, cancellationToken);
        if (registro == null) return null;

        var prices = await GetLatestPricesAsync(userId, registro, null, cancellationToken);
        var markets = StatsMarkets.Select(market);
        var items = prices.Values.OrderBy(row => row.ItemId)
            .Select(row => new RegistroStatsItemDto(row.ItemId, row.Name, row.Quantity,
                StatsMarkets.Map(markets, key => StatsHoldings.PricedHolding(row, key)))).ToArray();

        return new RegistroDetailDto(registro.Point(), StatsMarkets.Map(markets, registro.Totals.Price), false, items);
    }

    private async Task<Dictionary<int, PriceRow>> GetLatestPricesAsync(int userId, RegistroRow? registro, int[]? itemIds,
        CancellationToken cancellationToken) =>
        registro == null ? [] : StatsHoldings.PricesByItem(await statsDataService.GetPricesAsync(userId, default, [registro.Id], itemIds, cancellationToken));

    private Task<RegistroRow?> GetPeriodBaselineAsync(
        int userId, (DateOnly? From, DateOnly? To) bounds, RegistroRow? latest, string period, CancellationToken cancellationToken) =>
        latest == null ? Task.FromResult<RegistroRow?>(null)
            : statsDataService.GetLatestAtOrBeforeAsync(userId, bounds, StatsSeries.PeriodCutoff(latest.Date, period), cancellationToken);
}
