using SkinHolderAPI.DataService.Stats;
using SkinHolderAPI.DTOs.Stats;

namespace SkinHolderAPI.Application.Stats;

public static class StatsComparisons
{
    public static AttributionDto Attribution(RegistroRow registro, RegistroRow? baseline,
        IReadOnlyDictionary<int, PriceRow> current, IReadOnlyDictionary<int, PriceRow> previous, IReadOnlyDictionary<int, long> quantities,
        IReadOnlyList<string> markets)
    {
        if (baseline == null)
            return new AttributionDto(registro.Point(), null, true, [], StatsMarkets.Map(markets, _ => new AttributionMarketDto(null, 0, null)));

        var changes = StatsMarkets.Map(markets, market => StatsSeries.Change(registro.Totals.Price(market), baseline.Totals.Price(market)));
        var items = current.Keys.Union(previous.Keys).Order().Select(itemId =>
        {
            var price = current.GetValueOrDefault(itemId);
            var prior = previous.GetValueOrDefault(itemId);
            var quantity = quantities.GetValueOrDefault(itemId);
            var status = price == null ? "disappeared" : prior == null ? "new" : "retained";
            var contributions = StatsMarkets.Map(markets, market =>
            {
                var value = StatsHoldings.ValueChange(price, prior, quantity, market)?.Absolute;
                return value.HasValue ? new AttributionImpactDto(value.Value, StatsSeries.Percent(value, changes[market]?.Absolute)) : null;
            });

            return new AttributionItemDto(itemId, (price ?? prior)!.Name, quantity, status, contributions);
        }).ToArray();

        var totals = StatsMarkets.Map(markets, market =>
        {
            var total = changes[market];
            var estimated = items.Sum(item => item.Markets[market]?.Value ?? 0);
            return new AttributionMarketDto(total, estimated, total?.Absolute - estimated);
        });

        return new AttributionDto(registro.Point(), baseline.Point(), true, items, totals);
    }

    public static IReadOnlyList<MarketPairDto> Comparisons(MarketAmounts amounts, IReadOnlyList<string> markets)
    {
        var pairs = new List<MarketPairDto>();
        for (var index = 0; index < markets.Count; index++)
        {
            var market = markets[index];
            var value = amounts.Price(market);
            foreach (var referenceMarket in markets.Skip(index + 1))
            {
                var reference = amounts.Price(referenceMarket);
                pairs.Add(new MarketPairDto(market, referenceMarket, value - reference, value / reference));
            }
        }

        return pairs;
    }

    public static (IReadOnlyDictionary<string, int> Winners, int ComparableItems, int TiedItems, IReadOnlyList<ItemSpreadDto> TopSpreads)
        MarketRanks(IEnumerable<PriceRow> prices, IReadOnlyList<string> markets)
    {
        var winners = markets.ToDictionary(market => market, _ => 0);
        if (markets.Count < 2) return (winners, 0, 0, []);

        var ranked = new List<ItemSpreadDto>();
        var tied = 0;
        foreach (var row in prices)
        {
            var observed = markets.Select(market => (Market: market, Price: row.Price(market)))
                .Where(entry => entry.Price.HasValue).OrderByDescending(entry => entry.Price).ToArray();
            if (observed.Length < 2) continue;

            if (observed[0].Price == observed[1].Price) tied++;
            else winners[observed[0].Market]++;

            var spread = observed[0].Price!.Value - observed[^1].Price!.Value;
            ranked.Add(new ItemSpreadDto(row.ItemId, row.Name, spread, StatsMarkets.Map(markets, row.Price)));
        }

        return (winners, ranked.Count, tied, ranked.OrderByDescending(item => item.Spread).ThenBy(item => item.ItemId).Take(10).ToArray());
    }

    public static LiquidationDto Liquidation(IEnumerable<HoldingPosition> holdings, IReadOnlyDictionary<int, PriceRow> prices,
        string market, MarketFees fees)
    {
        var units = 0L;
        var pricedUnits = 0L;
        var gross = 0m;
        var net = 0m;
        foreach (var holding in holdings)
        {
            units += holding.Quantity;
            if (prices.GetValueOrDefault(holding.ItemId).Price(market) is not { } price) continue;

            pricedUnits += holding.Quantity;
            gross += price * holding.Quantity;
            net += (fees.NetUnitPrice(market, price) ?? 0) * holding.Quantity;
        }

        var reason = market == StatsMarkets.GamerPay ? "marketClosed" : pricedUnits == 0 ? "noPrices" : null;
        return new LiquidationDto(pricedUnits == 0 ? null : gross, reason == null ? net : null, fees.SaleFee(market), pricedUnits, units, reason);
    }
}
