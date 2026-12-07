namespace SkinHolderAPI.Application.Stats;

public class MarketFees
{
    public decimal SteamFeePercent { get; set; } = 5m;
    public decimal SteamCs2FeePercent { get; set; } = 10m;
    public decimal SteamMinimumFee { get; set; } = 0.01m;
    public decimal CSFloatSellerFeePercent { get; set; } = 2m;
    public decimal BuffSellerFeePercent { get; set; } = 2.5m;

    public bool IsValid() =>
        SteamFeePercent is >= 0 and <= 100 && SteamCs2FeePercent is >= 0 and <= 100 &&
        SteamMinimumFee >= 0 && CSFloatSellerFeePercent is >= 0 and < 100 && BuffSellerFeePercent is >= 0 and < 100;

    public decimal? BreakEven(string market, decimal? cost) => (market, cost) switch
    {
        (StatsMarkets.Steam, { } amount) =>
            amount + Math.Max(amount * SteamFeePercent / 100m, SteamMinimumFee) + amount * SteamCs2FeePercent / 100m,
        (StatsMarkets.CSFloat, { } amount) => amount / (1 - CSFloatSellerFeePercent / 100m),
        (StatsMarkets.Buff, { } amount) => amount / (1 - BuffSellerFeePercent / 100m),
        _ => null
    };
}
