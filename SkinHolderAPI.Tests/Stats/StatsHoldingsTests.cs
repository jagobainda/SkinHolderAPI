using SkinHolderAPI.Application.Stats;
using SkinHolderAPI.DataService.Stats;
using SkinHolderAPI.DTOs.Stats;

namespace SkinHolderAPI.Tests.Stats;

public class StatsHoldingsTests
{
    [Fact]
    public void ProfitLoss_GroupsCurrentPositionsByCostAndCountsMissingPrices()
    {
        HoldingPosition[] holdings =
        [
            new(1, "One", 2, 15m), new(2, "Two", 3, 36m), new(3, "Three", 4, 40m),
            new(4, "Four", 1, 10m), new(5, "Five", 1, 10m), new(6, "Six", 1, 3m)
        ];
        var prices = StatsHoldings.PricesByItem(
            [Price(1, 10, 0, 0), Price(2, 10, 0, 0), Price(3, 10, 0, 0), Price(4, 0, 10, 0), Price(6, 5, 0, 0)]);

        var positions = StatsHoldings.ProfitLoss(holdings, prices, StatsMarkets.Steam);

        Assert.Equal(new PositionGroupDto(2, 25m, 7m), positions.Profit);
        Assert.Equal(new PositionGroupDto(1, 30m, -6m), positions.Loss);
        Assert.Equal(new PositionGroupDto(1, 40m, 0m), positions.BreakEven);
        Assert.Equal(2, positions.UnpricedCount);
    }

    [Fact]
    public void Composition_CountsUnpricedHoldingsAndConcentratesOnlyPricedValue()
    {
        HoldingPosition[] holdings =
        [
            new(1, "StatTrak™ AK-47 | Redline (Field-Tested)", 3, 30m),
            new(2, "Souvenir AWP | Dragon Lore (Factory New)", 2, 20m),
            new(3, "Patch | Howl", 1, 10m),
            new(4, "AWP | Asiimov (Field-Tested)", 1, 10m)
        ];
        var items = holdings.Select(row => (row, ItemCategoryParser.Parse(row.Name)));
        var prices = StatsHoldings.PricesByItem([Price(1, 10, 0, 0), Price(2, 5, 0, 0), Price(3, 0, 0, 0)]);

        var composition = StatsHoldings.Composition(items, prices, StatsMarkets.Steam);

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
    [InlineData(5, 10, 1, 2, true)]
    [InlineData(100, 100, 0, 99, true)]
    [InlineData(0, 0, 0, 0, true)]
    [InlineData(-1, 10, 1, 2, false)]
    [InlineData(101, 10, 1, 2, false)]
    [InlineData(5, -1, 1, 2, false)]
    [InlineData(5, 101, 1, 2, false)]
    [InlineData(5, 10, -1, 2, false)]
    [InlineData(5, 10, 1, -1, false)]
    [InlineData(5, 10, 1, 100, false)]
    public void MarketFees_ValidateConfiguredBounds(int steam, int cs2, int minimum, int csFloat, bool expected)
    {
        var fees = new MarketFees
        {
            SteamFeePercent = steam,
            SteamCs2FeePercent = cs2,
            SteamMinimumFee = minimum,
            CSFloatSellerFeePercent = csFloat
        };

        Assert.Equal(expected, fees.IsValid());
    }

    [Fact]
    public void Concentration_UsesPricedItemsAndReturnsOrderedCumulativeShares()
    {
        var result = StatsHoldings.Concentration([null, 30m, 10m, 0m, 60m]);

        Assert.Equal(60m, result.Top1Percent);
        Assert.Equal(100m, result.Top5Percent);
        Assert.Equal(100m, result.Top10Percent);
        Assert.Equal(0.46m, result.Hhi);
        Assert.Equal([0m, 60m, 90m, 100m], result.Pareto.Select(point => point.CumulativePercent));

        var empty = StatsHoldings.Concentration([null, 0m]);
        Assert.Null(empty.Hhi);
        Assert.Empty(empty.Pareto);
    }

    [Fact]
    public void Holdings_UseWeightedAverageOverDuplicateInventoryRows()
    {
        var rows = new[] { new HoldingRow(1, "Item", 1, 10m), new HoldingRow(1, "Item", 3, 20m) };

        var holding = Assert.Single(StatsHoldings.Positions(rows));

        Assert.Equal(4, holding.Quantity);
        Assert.Equal(70m, holding.Invested);
        Assert.Equal(17.5m, holding.AveragePrice);
    }

    [Fact]
    public void Attribution_UsesOnlyOverlappingPricesWithCurrentQuantity()
    {
        var current = new RegistroRow(2, new DateTime(2026, 6, 5), new MarketAmounts(150, 100, 0));
        var baseline = new RegistroRow(1, new DateTime(2026, 6, 4), new MarketAmounts(100, 90, 0));
        var result = StatsComparisons.Attribution(current, baseline,
            StatsHoldings.PricesByItem([Price(1, 20, 0, 0), Price(2, 10, 0, 0)]),
            StatsHoldings.PricesByItem([Price(1, 10, 5, 0), Price(3, 10, 0, 0)]),
            new Dictionary<int, long> { [1] = 3, [2] = 2, [3] = 1 }, [StatsMarkets.Steam, StatsMarkets.GamerPay]);

        Assert.Equal(50m, result.Markets[StatsMarkets.Steam].TotalChange?.Absolute);
        Assert.Equal(30m, result.Markets[StatsMarkets.Steam].EstimatedContributions);
        Assert.Equal(20m, result.Markets[StatsMarkets.Steam].Residual);
        Assert.Equal(60m, result.Items[0].Markets[StatsMarkets.Steam]?.SharePercent);
        Assert.Null(result.Items[0].Markets[StatsMarkets.GamerPay]);
        Assert.Equal("new", result.Items[1].Status);
        Assert.Null(result.Items[1].Markets[StatsMarkets.Steam]);
        Assert.Equal("disappeared", result.Items[2].Status);
        Assert.Null(result.Items[2].Markets[StatsMarkets.Steam]);
    }

    [Fact]
    public void Fees_ApplySteamMinimumAndGrossUpBreakEven()
    {
        var fees = new MarketFees();

        Assert.Equal(100m, fees.NetUnitPrice(StatsMarkets.Steam, 115m));
        Assert.Equal(0.10m, fees.NetUnitPrice(StatsMarkets.Steam, 0.12m));
        Assert.Equal(0m, fees.NetUnitPrice(StatsMarkets.Steam, 0.01m));
        Assert.Equal(0.12m, fees.BreakEven(StatsMarkets.Steam, 0.10m));
        Assert.Equal(115m, fees.BreakEven(StatsMarkets.Steam, 100m));
        Assert.Equal(98m, fees.NetUnitPrice(StatsMarkets.CSFloat, 100m));
        Assert.Equal(100m, fees.BreakEven(StatsMarkets.CSFloat, 98m));
        Assert.Null(fees.NetUnitPrice(StatsMarkets.GamerPay, 100m));
        Assert.Null(fees.BreakEven(StatsMarkets.GamerPay, 100m));

        fees.CSFloatSellerFeePercent = 10m;
        Assert.Equal(90m, fees.NetUnitPrice(StatsMarkets.CSFloat, 100m));
    }

    [Fact]
    public void Liquidation_AppliesFeesPerUnitAndReportsPriceCoverage()
    {
        HoldingPosition[] holdings = [new(1, "One", 2, .2m), new(2, "Two", 3, 30m), new(3, "Three", 4, 40m)];
        var prices = StatsHoldings.PricesByItem([Price(1, .12m, 1m, 0), Price(2, 115m, 0, 100m), Price(3, 0, 0, 0)]);
        var fees = new MarketFees();

        var steam = StatsComparisons.Liquidation(holdings, prices, StatsMarkets.Steam, fees);
        Assert.Equal(300.2m, steam.NetValue);
        Assert.Equal(345.24m, steam.GrossPricedValue);
        Assert.Equal(5, steam.PricedUnits);
        Assert.Equal(9, steam.HoldingUnits);

        var gamerPay = StatsComparisons.Liquidation(holdings, prices, StatsMarkets.GamerPay, fees);
        Assert.Null(gamerPay.NetValue);
        Assert.Null(gamerPay.SaleFee);
        Assert.Equal("marketClosed", gamerPay.UnavailableReason);
        Assert.Equal(2m, gamerPay.GrossPricedValue);

        var unpriced = StatsComparisons.Liquidation(holdings, new Dictionary<int, PriceRow>(), StatsMarkets.Steam, fees);
        Assert.Null(unpriced.NetValue);
        Assert.Equal("noPrices", unpriced.UnavailableReason);
    }

    [Fact]
    public void ZeroPrices_DoNotCompeteOrEnterExtremaAndSpreads()
    {
        var markets = StatsMarkets.Select("all");
        var first = Price(1, 0, 20, 10);
        var second = Price(2, 10, 0, 0);
        var tie = Price(3, 15, 15, 0);

        var comparisons = StatsComparisons.Comparisons(first.Prices, markets);
        Assert.Null(comparisons[0].Spread);
        Assert.Null(comparisons[1].Ratio);
        Assert.Equal(10m, comparisons[2].Spread);
        Assert.Equal(2m, comparisons[2].Ratio);

        var ranking = StatsComparisons.MarketRanks([first, second, tie], markets);
        Assert.Equal(2, ranking.ComparableItems);
        Assert.Equal(1, ranking.TiedItems);
        Assert.Equal(1, ranking.Winners[StatsMarkets.GamerPay]);
        Assert.Equal(0, ranking.Winners[StatsMarkets.Steam]);
        Assert.Equal(10m, ranking.TopSpreads[0].Spread);

        var (maximum, minimum) = StatsSeries.Extremes(new[] { first, second, tie }.Select(row => (row.Point(), row.Price(StatsMarkets.Steam))));
        Assert.Equal(10m, minimum?.Value);
        Assert.Equal(15m, maximum?.Value);
        Assert.Null(StatsHoldings.ValueChange(second, first, 3, StatsMarkets.Steam));
    }

    [Fact]
    public void Movers_RankRelativeAndAbsoluteChangesSeparatelyWithoutUnpricedHoldings()
    {
        HoldingPosition[] holdings = [new(1, "One", 1, 0), new(2, "Two", 10, 0), new(3, "Three", 1, 0), new(4, "Four", 100, 0), new(5, "Five", 1, 0)];
        var current = StatsHoldings.PricesByItem([Price(1, 20, 0, 0), Price(2, 105, 0, 0), Price(3, 10, 0, 0), Price(4, 99, 0, 0), Price(5, 0, 0, 0)]);
        var baseline = StatsHoldings.PricesByItem([Price(1, 10, 0, 0), Price(2, 100, 0, 0), Price(3, 20, 0, 0), Price(4, 100, 0, 0), Price(5, 500, 0, 0)]);

        var movers = StatsHoldings.Movers(holdings, current, baseline, StatsMarkets.Steam, 1);

        Assert.Equal(1, Assert.Single(movers.RisersByPercent).ItemId);
        Assert.Equal(2, Assert.Single(movers.RisersByValue).ItemId);
        Assert.Equal(3, Assert.Single(movers.FallersByPercent).ItemId);
        Assert.Equal(4, Assert.Single(movers.FallersByValue).ItemId);
    }

    private static PriceRow Price(int itemId, decimal steam, decimal gamerPay, decimal csFloat) =>
        new(itemId, itemId, $"Item {itemId}", 1, new DateTime(2026, 6, 4), new MarketAmounts(steam, gamerPay, csFloat));
}
