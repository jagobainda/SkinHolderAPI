using SkinHolderAPI.DataService.Stats;
using SkinHolderAPI.DTOs.Stats;

namespace SkinHolderAPI.Application.Stats;

public static class StatsComparisons
{
    public static AttributionDto Attribution(RegistroRow registro, RegistroRow? baseline,
        IReadOnlyDictionary<int, PriceRow> current, IReadOnlyDictionary<int, PriceRow> previous, IReadOnlyList<string> markets)
    {
        if (baseline == null)
            return new AttributionDto(null, false, [], StatsMarkets.Map(markets, _ => new AttributionMarketDto(null, 0, null)));

        var changes = StatsMarkets.Map(markets, market => StatsSeries.Change(registro.Totals.Price(market), baseline.Totals.Price(market)));
        var rows = current.Values.Concat(previous.Values.Where(row => !current.ContainsKey(row.ItemId)));
        var items = rows.OrderBy(row => row.ItemId).Select(row =>
        {
            var price = current.GetValueOrDefault(row.ItemId);
            var prior = previous.GetValueOrDefault(row.ItemId);
            var status = price == null ? "disappeared" : prior == null ? "new" : "retained";
            var contributions = StatsMarkets.Map(markets, market =>
            {
                var value = StatsHoldings.ValueChange(price, prior, market)?.Absolute;
                return value.HasValue ? new AttributionImpactDto(value.Value, StatsSeries.Percent(value, changes[market]?.Absolute)) : null;
            });

            return new AttributionItemDto(row.ItemId, row.Name, row.Quantity, status, contributions);
        }).ToArray();

        var totals = StatsMarkets.Map(markets, market =>
        {
            var total = changes[market];
            var contributions = items.Select(item => item.Markets[market]).OfType<AttributionImpactDto>().Sum(impact => impact.Value);
            return new AttributionMarketDto(total, contributions, total?.Absolute - contributions);
        });

        return new AttributionDto(baseline.Point(), false, items, totals);
    }
}
