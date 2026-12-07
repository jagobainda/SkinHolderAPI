using SkinHolderAPI.DataService.Stats;
using SkinHolderAPI.DTOs.Stats;

namespace SkinHolderAPI.Application.Stats;

public static class StatsHoldings
{
    public static Dictionary<int, PriceRow> PricesByItem(IEnumerable<PriceRow> prices) =>
        prices.ToDictionary(row => row.ItemId);

    public static decimal? Price(this PriceRow? row, string market) => row?.Prices.Price(market);

    public static decimal? Value(this PriceRow? row, string market) => row.Price(market) * row?.Quantity;

    public static PricedHoldingDto PricedHolding(PriceRow row, string market) =>
        new(row.Price(market), row.Value(market));

    public static ChangeDto? ValueChange(PriceRow? current, PriceRow? baseline, string market) =>
        StatsSeries.Change(current.Value(market), baseline.Value(market));

    public static decimal? SumAvailable(IEnumerable<decimal?> values)
    {
        var sum = default(decimal?);
        foreach (var value in values.OfType<decimal>())
            sum = sum.GetValueOrDefault() + value;

        return sum;
    }

    public static ChangeDto? ProfitLoss(IEnumerable<HoldingRow> holdings, IReadOnlyDictionary<int, PriceRow> prices, string market)
    {
        var comparable = holdings.Select(row => (row.Invested, Value: prices.GetValueOrDefault(row.ItemId).Price(market) * row.Quantity))
            .Where(row => row.Invested.HasValue && row.Value.HasValue).ToArray();

        return comparable.Length == 0 ? null : StatsSeries.Change(comparable.Sum(row => row.Value), comparable.Sum(row => row.Invested));
    }

    public static MarketMoversDto Movers(IEnumerable<PriceRow> current, IReadOnlyDictionary<int, PriceRow> baseline, string market, int limit)
    {
        var risers = new List<MoverDto>();
        var fallers = new List<MoverDto>();
        foreach (var row in current)
        {
            if (!baseline.TryGetValue(row.ItemId, out var prior) || row.Price(market) is not { } price ||
                prior.Price(market) is not { } previousPrice || price == previousPrice) continue;

            var change = new ChangeDto(price * row.Quantity - previousPrice * prior.Quantity,
                StatsSeries.Percent(price - previousPrice, previousPrice));
            var mover = new MoverDto(row.ItemId, row.Name, row.Quantity, change);
            (price > previousPrice ? risers : fallers).Add(mover);
        }

        return new MarketMoversDto(
            risers.OrderByDescending(row => row.Change.Percent).ThenBy(row => row.ItemId).Take(limit).ToArray(),
            fallers.OrderBy(row => row.Change.Percent).ThenBy(row => row.ItemId).Take(limit).ToArray());
    }

    public static MarketCompositionDto Composition(IEnumerable<(PriceRow Price, ItemCategoryDto Category)> items, string market)
    {
        var rows = items.Select(item => (item.Price, item.Category, Value: item.Price.Value(market))).ToArray();

        return new MarketCompositionDto(new Dictionary<string, IReadOnlyList<CompositionGroupDto>>
        {
            ["type"] = Group(category => category.Type),
            ["wear"] = Group(category => category.Wear ?? "none"),
            ["statTrak"] = Group(category => category.IsStatTrak ? "true" : "false"),
            ["souvenir"] = Group(category => category.IsSouvenir ? "true" : "false"),
            ["weapon"] = Group(category => category.Weapon ?? "none")
        }, Concentration(rows.Select(row => row.Value)));

        CompositionGroupDto[] Group(Func<ItemCategoryDto, string> key) =>
            rows.GroupBy(row => key(row.Category)).Select(group => new CompositionGroupDto(group.Key, group.Count(),
                group.Sum(row => (long)row.Price.Quantity), SumAvailable(group.Select(row => row.Value))))
                .OrderByDescending(group => group.Value).ThenBy(group => group.Group, StringComparer.Ordinal).ToArray();
    }

    public static ConcentrationDto Concentration(IEnumerable<decimal?> values)
    {
        var ranked = values.OfType<decimal>().OrderDescending().ToArray();
        var total = ranked.Sum();
        if (total == 0) return new ConcentrationDto(null, null, null, null, []);

        var cumulative = 0m;
        var hhi = 0m;
        var pareto = new List<ParetoPointDto> { new(0, 0) };
        foreach (var value in ranked)
        {
            var share = value / total;
            hhi += share * share;
            cumulative += value;
            pareto.Add(new ParetoPointDto(pareto.Count, cumulative / total * 100m));
        }

        decimal Top(int size) => pareto[Math.Min(size, ranked.Length)].CumulativePercent;

        return new ConcentrationDto(Top(1), Top(5), Top(10), hhi, pareto);
    }
}
