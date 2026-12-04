namespace SkinHolderAPI.Application.Stats;

public class MarketFees
{
    public decimal SteamFeePercent { get; set; } = 5m;
    public decimal SteamCs2FeePercent { get; set; } = 10m;
    public decimal SteamMinimumFee { get; set; } = 0.01m;
    public decimal CSFloatSellerFeePercent { get; set; } = 2m;

    public bool IsValid() =>
        SteamFeePercent is >= 0 and <= 100 && SteamCs2FeePercent is >= 0 and <= 100 &&
        SteamMinimumFee >= 0 && CSFloatSellerFeePercent is >= 0 and < 100;

    public decimal? BreakEven(string market, decimal cost) => market switch
    {
        StatsMarkets.Steam => cost + Math.Max(cost * SteamFeePercent / 100m, SteamMinimumFee) + cost * SteamCs2FeePercent / 100m,
        StatsMarkets.CSFloat => cost / (1 - CSFloatSellerFeePercent / 100m),
        _ => null
    };
}
