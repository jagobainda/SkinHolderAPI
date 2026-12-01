using SkinHolderAPI.DTOs.Stats;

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

    public MarketSaleFeeDto? SaleFee(string market) => market switch
    {
        StatsMarkets.Steam => new MarketSaleFeeDto(SteamFeePercent, SteamCs2FeePercent, SteamMinimumFee, "sellerProceeds"),
        StatsMarkets.CSFloat => new MarketSaleFeeDto(CSFloatSellerFeePercent, null, null, "grossPrice"),
        _ => null
    };

    public decimal? NetUnitPrice(string market, decimal gross)
    {
        var steamRate = SteamFeePercent / 100m;
        var gameRate = SteamCs2FeePercent / 100m;
        return market switch
        {
            StatsMarkets.Steam => Math.Max(0, Math.Min(gross / (1 + steamRate + gameRate), (gross - SteamMinimumFee) / (1 + gameRate))),
            StatsMarkets.CSFloat => gross * (1 - CSFloatSellerFeePercent / 100m),
            _ => null
        };
    }

    public decimal? BreakEven(string market, decimal cost) => market switch
    {
        StatsMarkets.Steam => cost + Math.Max(cost * SteamFeePercent / 100m, SteamMinimumFee) + cost * SteamCs2FeePercent / 100m,
        StatsMarkets.CSFloat => cost / (1 - CSFloatSellerFeePercent / 100m),
        _ => null
    };
}
