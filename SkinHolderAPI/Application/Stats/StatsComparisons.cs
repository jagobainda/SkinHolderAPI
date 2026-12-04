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
            return new AttributionDto(null, true, [], StatsMarkets.Map(markets, _ => new AttributionMarketDto(null, 0, null)));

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

        return new AttributionDto(baseline.Point(), true, items, totals);
    }
}
