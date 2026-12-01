using SkinHolderAPI.DataService.Stats;
using SkinHolderAPI.DTOs.Stats;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.Application.Stats;

public partial class StatsLogic
{
    public async Task<ItemsDto> GetItemsAsync(int userId, StatsPageQuery query, CancellationToken cancellationToken)
    {
        var bounds = query.GetBounds();
        var latest = await statsDataService.GetLatestRegistroAsync(userId, bounds, cancellationToken);
        var baselines = new Dictionary<string, RegistroRow?>
        {
            ["previous"] = latest == null ? null : await statsDataService.GetPreviousRegistroAsync(userId, latest, bounds, cancellationToken),
            ["7d"] = await GetPeriodBaselineAsync(userId, bounds, latest, "7d", cancellationToken),
            ["30d"] = await GetPeriodBaselineAsync(userId, bounds, latest, "30d", cancellationToken)
        };
        var holdings = await GetPositionsAsync(userId, cancellationToken);
        var prices = await GetLatestPricesAsync(userId, latest, cancellationToken);
        var selected = Page(holdings, query);
        var itemIds = selected.Select(row => row.ItemId).ToArray();
        var baselineIds = baselines.Values.OfType<RegistroRow>().Select(row => row.Id).Distinct().ToArray();
        var baselinePrices = await statsDataService.GetPricesAsync(userId, default, baselineIds, itemIds, cancellationToken);
        var pricesByRegistro = baselinePrices.GroupBy(row => row.RegistroId)
            .ToDictionary(group => group.Key, StatsHoldings.PricesByItem);
        var markets = StatsMarkets.Select(query.Market);
        var extremes = latest == null ? [] : await statsDataService.GetPriceExtremesAsync(userId, bounds, itemIds, markets, cancellationToken);
        var extremesByItemMarket = extremes.ToDictionary(row => (row.ItemId, row.Market));
        var pricedValues = StatsMarkets.Map(markets, market =>
            holdings.Sum(holding => prices.GetValueOrDefault(holding.ItemId).Price(market) * holding.Quantity));

        var items = selected.Select(holding =>
        {
            var current = prices.GetValueOrDefault(holding.ItemId);
            var values = StatsMarkets.Map(markets, market =>
            {
                var price = current.Price(market);
                var value = price * holding.Quantity;
                var extrema = extremesByItemMarket.GetValueOrDefault((holding.ItemId, market));
                var maximum = extrema == null ? null : new PriceExtremeDto(
                    new RegistroPointDto(extrema.MaximumRegistroId, SpainTime.ToOffset(extrema.MaximumDate)), extrema.MaximumPrice);
                var minimum = extrema == null ? null : new PriceExtremeDto(
                    new RegistroPointDto(extrema.MinimumRegistroId, SpainTime.ToOffset(extrema.MinimumDate)), extrema.MinimumPrice);
                var changes = baselines.ToDictionary(entry => entry.Key, entry => entry.Value == null
                    ? null
                    : StatsHoldings.ValueChange(current, pricesByRegistro.GetValueOrDefault(entry.Value.Id)?.GetValueOrDefault(holding.ItemId), holding.Quantity, market));

                return new ItemMarketDto(price, value, StatsSeries.Change(value, holding.Invested),
                    StatsSeries.Percent(value, pricedValues[market]), changes, maximum, minimum, marketFees.Value.BreakEven(market, holding.AveragePrice));
            });

            return new HoldingDto(holding.ItemId, holding.Name, holding.Quantity, holding.AveragePrice, holding.Invested, values);
        }).ToArray();

        return new ItemsDto(latest?.Point(), baselines.ToDictionary(entry => entry.Key, entry => entry.Value?.Point()),
            true, new PageDto<HoldingDto>(query.Page, query.PageSize, holdings.Length, items),
            StatsMarkets.Map(markets, market => StatsHoldings.ProfitLoss(holdings, prices, market)));
    }

    public async Task<ItemHistoryDto> GetItemHistoryAsync(int userId, int itemId, StatsQuery query, CancellationToken cancellationToken)
    {
        var holdings = await statsDataService.GetHoldingsAsync(userId, itemId, cancellationToken);
        var prices = await statsDataService.GetPricesAsync(userId, query.GetBounds(), null, [itemId], cancellationToken);
        var quantity = holdings.Sum(row => (long)row.Quantity);
        var markets = StatsMarkets.Select(query.Market);
        var history = prices.GroupBy(row => row.RegistroId).Select(group => group.MaxBy(row => row.Id)!)
            .OrderBy(row => row.Date).ThenBy(row => row.RegistroId)
            .Select(row => new ItemSnapshotDto(row.Point(), StatsMarkets.Map(markets, market => StatsHoldings.PricedHolding(row, quantity, market))))
            .ToArray();

        return new ItemHistoryDto(itemId, holdings.FirstOrDefault()?.Name ?? prices.FirstOrDefault()?.Name, quantity, true, history);
    }

    public async Task<MoversDto> GetMoversAsync(int userId, StatsMoversQuery query, CancellationToken cancellationToken)
    {
        var latest = await statsDataService.GetLatestRegistroAsync(userId, default, cancellationToken);
        var baseline = await GetPeriodBaselineAsync(userId, default, latest, query.Period, cancellationToken);
        var markets = StatsMarkets.Select(query.Market);
        if (latest == null || baseline == null)
            return new MoversDto(query.Period, latest?.Point(), null, true, StatsMarkets.Map(markets, _ => new MarketMoversDto([], [], [], [])));

        var holdings = await GetPositionsAsync(userId, cancellationToken);
        var prices = await statsDataService.GetPricesAsync(userId, default, [latest.Id, baseline.Id], null, cancellationToken);
        var byRegistro = prices.ToLookup(row => row.RegistroId);
        var current = StatsHoldings.PricesByItem(byRegistro[latest.Id]);
        var earlier = StatsHoldings.PricesByItem(byRegistro[baseline.Id]);

        return new MoversDto(query.Period, latest.Point(), baseline.Point(), true,
            StatsMarkets.Map(markets, market => StatsHoldings.Movers(holdings, current, earlier, market, query.Limit)));
    }

    public async Task<CompositionDto> GetCompositionAsync(int userId, StatsQuery query, CancellationToken cancellationToken)
    {
        var latest = await statsDataService.GetLatestRegistroAsync(userId, query.GetBounds(), cancellationToken);
        var holdings = await GetPositionsAsync(userId, cancellationToken);
        var prices = await GetLatestPricesAsync(userId, latest, cancellationToken);
        var categories = holdings.Select(row => (row, ItemCategoryParser.Parse(row.Name))).ToArray();

        return new CompositionDto(latest?.Point(), true, StatsMarkets.Map(StatsMarkets.Select(query.Market),
            market => StatsHoldings.Composition(categories, prices, market)));
    }

    private static IReadOnlyList<HoldingPosition> Page(HoldingPosition[] holdings, StatsPageQuery query)
    {
        var skip = (long)(query.Page - 1) * query.PageSize;
        return skip >= holdings.Length ? [] : holdings.OrderBy(row => row.ItemId).Skip((int)skip).Take(query.PageSize).ToArray();
    }
}
