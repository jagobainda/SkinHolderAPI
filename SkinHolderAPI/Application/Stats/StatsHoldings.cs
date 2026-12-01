using SkinHolderAPI.DataService.Stats;
using SkinHolderAPI.DTOs.Stats;

namespace SkinHolderAPI.Application.Stats;

public record HoldingPosition(int ItemId, string Name, long Quantity, decimal Invested)
{
    public decimal AveragePrice => Invested / Quantity;
}

public static class StatsHoldings
{
    public static HoldingPosition[] Positions(IEnumerable<HoldingRow> holdings) =>
        holdings.GroupBy(row => row.ItemId).Select(group => new HoldingPosition(group.Key, group.First().Name,
            group.Sum(row => (long)row.Quantity), group.Sum(row => row.Quantity * row.AveragePrice))).ToArray();

    public static Dictionary<int, PriceRow> PricesByItem(IEnumerable<PriceRow> prices) =>
        prices.GroupBy(row => row.ItemId).ToDictionary(group => group.Key, group => group.MaxBy(row => row.Id)!);

    public static decimal? Price(this PriceRow? row, string market) => row?.Prices.Price(market);

    public static PricedHoldingDto PricedHolding(PriceRow price, long quantity, string market)
    {
        var unitPrice = price.Price(market);
        return new PricedHoldingDto(unitPrice, unitPrice * quantity);
    }

    public static ChangeDto? ValueChange(PriceRow? current, PriceRow? baseline, long quantity, string market) =>
        StatsSeries.Change(current.Price(market) * quantity, baseline.Price(market) * quantity);

    public static PositionsDto ProfitLoss(IEnumerable<HoldingPosition> holdings, IReadOnlyDictionary<int, PriceRow> prices, string market)
    {
        var profit = new PositionGroupDto(0, 0, 0);
        var loss = new PositionGroupDto(0, 0, 0);
        var even = new PositionGroupDto(0, 0, 0);
        var unpriced = 0;
        foreach (var holding in holdings)
        {
            if (prices.GetValueOrDefault(holding.ItemId).Price(market) is not { } price)
            {
                unpriced++;
                continue;
            }

            var value = price * holding.Quantity;
            var change = value - holding.Invested;
            if (change > 0) profit = Add(profit, value, change);
            else if (change < 0) loss = Add(loss, value, change);
            else even = Add(even, value, change);
        }

        return new PositionsDto(profit, loss, even, unpriced);
    }

    public static MarketMoversDto Movers(IEnumerable<HoldingPosition> holdings, IReadOnlyDictionary<int, PriceRow> current,
        IReadOnlyDictionary<int, PriceRow> baseline, string market, int limit)
    {
        var risers = new List<MoverDto>();
        var fallers = new List<MoverDto>();
        foreach (var holding in holdings)
        {
            var change = ValueChange(current.GetValueOrDefault(holding.ItemId), baseline.GetValueOrDefault(holding.ItemId), holding.Quantity, market);
            if (change == null || change.Absolute == 0) continue;

            var mover = new MoverDto(holding.ItemId, holding.Name, holding.Quantity, change);
            (change.Absolute > 0 ? risers : fallers).Add(mover);
        }

        return new MarketMoversDto(
            risers.OrderByDescending(row => row.Change.Percent).ThenBy(row => row.ItemId).Take(limit).ToArray(),
            fallers.OrderBy(row => row.Change.Percent).ThenBy(row => row.ItemId).Take(limit).ToArray(),
            risers.OrderByDescending(row => row.Change.Absolute).ThenBy(row => row.ItemId).Take(limit).ToArray(),
            fallers.OrderBy(row => row.Change.Absolute).ThenBy(row => row.ItemId).Take(limit).ToArray());
    }

    public static MarketCompositionDto Composition(IEnumerable<(HoldingPosition Holding, ItemCategoryDto Category)> items,
        IReadOnlyDictionary<int, PriceRow> prices, string market)
    {
        var rows = items.Select(item => (item.Holding, item.Category,
            Value: prices.GetValueOrDefault(item.Holding.ItemId).Price(market) * item.Holding.Quantity)).ToArray();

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
                group.Sum(row => row.Holding.Quantity), group.Any(row => row.Value.HasValue) ? group.Sum(row => row.Value) : null))
                .OrderByDescending(group => group.Value).ThenBy(group => group.Group, StringComparer.Ordinal).ToArray();
    }

    public static ConcentrationDto Concentration(IEnumerable<decimal?> values)
    {
        var ranked = values.OfType<decimal>().Where(value => value > 0).OrderDescending().ToArray();
        if (ranked.Length == 0) return new ConcentrationDto(null, null, null, null, []);

        var total = ranked.Sum();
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

    private static PositionGroupDto Add(PositionGroupDto group, decimal value, decimal change) =>
        new(group.Count + 1, group.Value + value, group.ProfitLoss + change);
}
