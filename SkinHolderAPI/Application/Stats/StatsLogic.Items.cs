using SkinHolderAPI.DataService.Stats;
using SkinHolderAPI.DTOs.Stats;

namespace SkinHolderAPI.Application.Stats;

public partial class StatsLogic
{
    public async Task<ItemsDto> GetItemsAsync(int userId, StatsPageQuery query, CancellationToken cancellationToken)
    {
        var bounds = query.GetBounds();
        var latest = await statsDataService.GetLatestRegistroAsync(userId, bounds, cancellationToken);
        var baselines = new Dictionary<string, RegistroRow?>
        {
            ["7d"] = await GetPeriodBaselineAsync(userId, bounds, latest, "7d", cancellationToken),
            ["30d"] = await GetPeriodBaselineAsync(userId, bounds, latest, "30d", cancellationToken)
        };
        var holdings = await statsDataService.GetHoldingsAsync(userId, null, cancellationToken);
        var selected = Page(holdings, query);
        var itemIds = selected.Select(row => row.ItemId).ToArray();
        var prices = await GetLatestPricesAsync(userId, latest, itemIds, cancellationToken);
        var baselineIds = baselines.Values.OfType<RegistroRow>().Select(row => row.Id).Distinct().ToArray();
        var baselinePrices = await statsDataService.GetPricesAsync(userId, default, baselineIds, itemIds, cancellationToken);
        var pricesByRegistro = baselinePrices.GroupBy(row => row.RegistroId)
            .ToDictionary(group => group.Key, StatsHoldings.PricesByItem);
        var markets = StatsMarkets.Select(query.Market);

        var items = selected.Select(holding =>
        {
            var current = prices.GetValueOrDefault(holding.ItemId);
            var values = StatsMarkets.Map(markets, market =>
            {
                var price = current.Price(market);
                var changes = baselines.ToDictionary(entry => entry.Key, entry => entry.Value == null
                    ? null
                    : StatsHoldings.ValueChange(current, pricesByRegistro.GetValueOrDefault(entry.Value.Id)?.GetValueOrDefault(holding.ItemId), market));

                return new ItemMarketDto(price, current.Value(market), StatsSeries.Change(price * holding.Quantity, holding.Invested),
                    changes, marketFees.Value.BreakEven(market, holding.AveragePrice));
            });

            return new HoldingDto(holding.ItemId, holding.Name, holding.Quantity, holding.AveragePrice, holding.Invested, values);
        }).ToArray();

        return new ItemsDto(latest?.Point(), baselines.ToDictionary(entry => entry.Key, entry => entry.Value?.Point()),
            true, new PageDto<HoldingDto>(query.Page, query.PageSize, holdings.Count, items));
    }

    public async Task<ItemHistoryDto> GetItemHistoryAsync(int userId, int itemId, StatsQuery query, CancellationToken cancellationToken)
    {
        var holding = (await statsDataService.GetHoldingsAsync(userId, itemId, cancellationToken)).SingleOrDefault();
        var prices = await statsDataService.GetPricesAsync(userId, query.GetBounds(), null, [itemId], cancellationToken);
        var markets = StatsMarkets.Select(query.Market);
        var history = prices.OrderBy(row => row.Date).ThenBy(row => row.RegistroId)
            .Select(row => new ItemSnapshotDto(row.Point(), StatsMarkets.Map(markets, market => StatsHoldings.PricedHolding(row, market))))
            .ToArray();

        return new ItemHistoryDto(itemId, holding?.Name ?? prices.FirstOrDefault()?.Name, holding?.Quantity ?? 0, false, history);
    }

    public async Task<MoversDto> GetMoversAsync(int userId, StatsMoversQuery query, CancellationToken cancellationToken)
    {
        var latest = await statsDataService.GetLatestRegistroAsync(userId, default, cancellationToken);
        var baseline = await GetPeriodBaselineAsync(userId, default, latest, query.Period, cancellationToken);
        var markets = StatsMarkets.Select(query.Market);
        if (latest == null || baseline == null)
            return new MoversDto(latest?.Point(), null, StatsMarkets.Map(markets, _ => new MarketMoversDto([], [])));

        var prices = await statsDataService.GetPricesAsync(userId, default, [latest.Id, baseline.Id], null, cancellationToken);
        var byRegistro = prices.ToLookup(row => row.RegistroId);
        var earlier = StatsHoldings.PricesByItem(byRegistro[baseline.Id]);

        return new MoversDto(latest.Point(), baseline.Point(),
            StatsMarkets.Map(markets, market => StatsHoldings.Movers(byRegistro[latest.Id], earlier, market, query.Limit)));
    }

    public async Task<CompositionDto> GetCompositionAsync(int userId, StatsQuery query, CancellationToken cancellationToken)
    {
        var latest = await statsDataService.GetLatestRegistroAsync(userId, query.GetBounds(), cancellationToken);
        var prices = await GetLatestPricesAsync(userId, latest, null, cancellationToken);
        var categories = prices.Values.Select(row => (row, ItemCategoryParser.Parse(row.Name))).ToArray();

        return new CompositionDto(latest?.Point(), false, StatsMarkets.Map(StatsMarkets.Select(query.Market),
            market => StatsHoldings.Composition(categories, market)));
    }

    private static IReadOnlyList<HoldingRow> Page(IReadOnlyList<HoldingRow> holdings, StatsPageQuery query)
    {
        var skip = (long)(query.Page - 1) * query.PageSize;
        return skip >= holdings.Count ? [] : holdings.OrderBy(row => row.ItemId).Skip((int)skip).Take(query.PageSize).ToArray();
    }
}
