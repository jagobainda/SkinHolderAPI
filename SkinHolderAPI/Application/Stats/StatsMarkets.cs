using SkinHolderAPI.DataService.Stats;

namespace SkinHolderAPI.Application.Stats;

public static class StatsMarkets
{
    public const string Steam = "steam";
    public const string GamerPay = "gamerpay";
    public const string CSFloat = "csfloat";

    private static readonly IReadOnlyList<string> All = [Steam, GamerPay, CSFloat];

    public static IReadOnlyList<string> Select(string market) => market == "all" ? All : [market];

    public static IReadOnlyDictionary<string, T> Map<T>(IReadOnlyList<string> markets, Func<string, T> value) =>
        markets.ToDictionary(market => market, value);

    public static decimal? Price(this MarketAmounts amounts, string market)
    {
        var price = market switch
        {
            Steam => amounts.Steam,
            GamerPay => amounts.GamerPay,
            CSFloat => amounts.CSFloat,
            _ => throw new ArgumentOutOfRangeException(nameof(market))
        };

        return price > 0 ? price : null;
    }
}
