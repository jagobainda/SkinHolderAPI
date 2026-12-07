using SkinHolderAPI.Application.Stats;
using SkinHolderAPI.DataService.Stats;
using SkinHolderAPI.DTOs.Stats;

namespace SkinHolderAPI.Tests.Stats;

public class StatsHoldingsTests
{
    [Fact]
    public void Composition_CountsUnpricedRowsAndUsesStoredQuantities()
    {
        PriceRow[] prices =
        [
            Price(1, 10m, 3) with { Name = "StatTrak™ AK-47 | Redline (Field-Tested)" },
            Price(2, 5m, 2) with { Name = "Souvenir AWP | Dragon Lore (Factory New)" },
            Price(3, null) with { Name = "Patch | Howl" },
            Price(4, null) with { Name = "AWP | Asiimov (Field-Tested)" }
        ];
        var items = prices.Select(row => (row, ItemCategoryParser.Parse(row.Name)));

        var composition = StatsHoldings.Composition(items, StatsMarkets.Steam);

        Assert.Equal([new CompositionGroupDto("weaponSkin", 3, 6, 40m), new CompositionGroupDto("patch", 1, 1, null)], composition.Groups["type"]);
        Assert.Contains(new CompositionGroupDto("FT", 2, 4, 30m), composition.Groups["wear"]);
        Assert.Contains(new CompositionGroupDto("true", 1, 3, 30m), composition.Groups["statTrak"]);
        Assert.Contains(new CompositionGroupDto("true", 1, 2, 10m), composition.Groups["souvenir"]);
        Assert.Contains(new CompositionGroupDto("AWP", 2, 3, 10m), composition.Groups["weapon"]);
        Assert.Equal(75m, composition.Concentration.Top1Percent);
        Assert.Equal(100m, composition.Concentration.Top5Percent);
        Assert.Equal(100m, composition.Concentration.Top10Percent);
        Assert.Equal(0.625m, composition.Concentration.Hhi);
        Assert.Equal([0m, 75m, 100m], composition.Concentration.Pareto.Select(point => point.CumulativePercent));
    }

    [Theory]
    [InlineData(5, 10, 1, 2, 3, true)]
    [InlineData(100, 100, 0, 99, 99, true)]
    [InlineData(0, 0, 0, 0, 0, true)]
    [InlineData(-1, 10, 1, 2, 3, false)]
    [InlineData(101, 10, 1, 2, 3, false)]
    [InlineData(5, -1, 1, 2, 3, false)]
    [InlineData(5, 101, 1, 2, 3, false)]
    [InlineData(5, 10, -1, 2, 3, false)]
    [InlineData(5, 10, 1, -1, 3, false)]
    [InlineData(5, 10, 1, 100, 3, false)]
    [InlineData(5, 10, 1, 2, -1, false)]
    [InlineData(5, 10, 1, 2, 100, false)]
    public void MarketFees_ValidateConfiguredBounds(int steam, int cs2, int minimum, int csFloat, int buff, bool expected)
    {
        var fees = new MarketFees
        {
            SteamFeePercent = steam,
            SteamCs2FeePercent = cs2,
            SteamMinimumFee = minimum,
            CSFloatSellerFeePercent = csFloat,
            BuffSellerFeePercent = buff
        };

        Assert.Equal(expected, fees.IsValid());
    }

    [Fact]
    public void Concentration_UsesPricedItemsAndReturnsOrderedCumulativeShares()
    {
        var result = StatsHoldings.Concentration([null, 30m, 10m, 60m]);

        Assert.Equal(60m, result.Top1Percent);
        Assert.Equal(100m, result.Top5Percent);
        Assert.Equal(100m, result.Top10Percent);
        Assert.Equal(0.46m, result.Hhi);
        Assert.Equal([0m, 60m, 90m, 100m], result.Pareto.Select(point => point.CumulativePercent));

        var empty = StatsHoldings.Concentration([null]);
        Assert.Null(empty.Hhi);
        Assert.Empty(empty.Pareto);
    }

    [Fact]
    public void ProfitLoss_UsesOnlyPositionsWithBothCurrentCostAndSnapshotPrice()
    {
        HoldingRow[] holdings = [new(1, "One", 2, 10m), new(2, "Two", 3, null), new(3, "Three", 1, 20m)];
        var prices = StatsHoldings.PricesByItem([Price(1, 15m), Price(2, 6m), Price(3, null)]);

        Assert.Equal(new ChangeDto(10m, 50m), StatsHoldings.ProfitLoss(holdings, prices, StatsMarkets.Steam));
        Assert.Null(StatsHoldings.ProfitLoss(holdings, prices, StatsMarkets.Buff));
        Assert.Equal(40m, StatsHoldings.SumAvailable(holdings.Select(row => row.Invested)));
    }

    [Fact]
    public void Attribution_UsesEachSnapshotsStoredQuantityForComparablePrices()
    {
        var current = new RegistroRow(2, new DateTime(2026, 6, 5), new MarketAmounts(150, null, 100));
        var baseline = new RegistroRow(1, new DateTime(2026, 6, 4), new MarketAmounts(100, null, 90));
        var result = StatsComparisons.Attribution(current, baseline,
            StatsHoldings.PricesByItem([Price(1, 20m, 3), Price(2, 10m, 2)]),
            StatsHoldings.PricesByItem([Price(1, 10m, 2, buff: 5m), Price(3, 10m, 4)]), [StatsMarkets.Steam, StatsMarkets.Buff]);

        Assert.False(result.IsApproximation);
        Assert.Equal(50m, result.Markets[StatsMarkets.Steam].TotalChange?.Absolute);
        Assert.Equal(40m, result.Markets[StatsMarkets.Steam].EstimatedContributions);
        Assert.Equal(10m, result.Markets[StatsMarkets.Steam].Residual);
        Assert.Equal(80m, result.Items[0].Markets[StatsMarkets.Steam]?.SharePercent);
        Assert.Null(result.Items[0].Markets[StatsMarkets.Buff]);
        Assert.Equal(10m, result.Markets[StatsMarkets.Buff].Residual);
        Assert.Equal("new", result.Items[1].Status);
        Assert.Null(result.Items[1].Markets[StatsMarkets.Steam]);
        Assert.Equal("disappeared", result.Items[2].Status);
        Assert.Equal(4, result.Items[2].Quantity);
        Assert.Null(result.Items[2].Markets[StatsMarkets.Steam]);
    }

    [Fact]
    public void Fees_ApplySteamMinimumAndGrossUpBreakEven()
    {
        var fees = new MarketFees();

        Assert.Equal(0.12m, fees.BreakEven(StatsMarkets.Steam, 0.10m));
        Assert.Equal(115m, fees.BreakEven(StatsMarkets.Steam, 100m));
        Assert.Equal(100m, fees.BreakEven(StatsMarkets.CSFloat, 98m));
        Assert.Equal(100m, fees.BreakEven(StatsMarkets.Buff, 97.5m));
        Assert.Null(fees.BreakEven(StatsMarkets.Buff, null));

        fees.CSFloatSellerFeePercent = 10m;
        fees.BuffSellerFeePercent = 20m;
        Assert.Equal(100m, fees.BreakEven(StatsMarkets.CSFloat, 90m));
        Assert.Equal(100m, fees.BreakEven(StatsMarkets.Buff, 80m));
    }

    [Fact]
    public void MissingPrices_DoNotProduceValueChanges()
    {
        var first = Price(1, null);
        var second = Price(2, 10m);

        Assert.Null(StatsHoldings.ValueChange(second, first, StatsMarkets.Steam));
        Assert.Null(StatsHoldings.ValueChange(first, second, StatsMarkets.Steam));
    }

    [Fact]
    public void Movers_RankByUnitPriceAndReportChangeInStoredValue()
    {
        PriceRow[] current = [Price(1, 20m, 2), Price(2, 105m, 10), Price(3, 10m), Price(4, 99m, 100), Price(5, null)];
        var baseline = StatsHoldings.PricesByItem([Price(1, 10m, 5), Price(2, 100m), Price(3, 20m), Price(4, 100m), Price(5, 500m)]);

        var movers = StatsHoldings.Movers(current, baseline, StatsMarkets.Steam, 1);

        var riser = Assert.Single(movers.RisersByPercent);
        Assert.Equal(1, riser.ItemId);
        Assert.Equal(new ChangeDto(-10m, 100m), riser.Change);
        Assert.Equal(3, Assert.Single(movers.FallersByPercent).ItemId);
    }

    private static PriceRow Price(int itemId, decimal? steam, int quantity = 1, decimal? buff = null) =>
        new(itemId, itemId, $"Item {itemId}", 1, new DateTime(2026, 6, 4), quantity, new MarketAmounts(steam, null, buff));
}
