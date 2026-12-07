using SkinHolderAPI.DataService.Stats;

namespace SkinHolderAPI.Application.Stats;

public static class StatsMarkets
{
    public const string Steam = "steam";
    public const string CSFloat = "csfloat";
    public const string Buff = "buff";

    private static readonly IReadOnlyList<string> All = [Steam, CSFloat, Buff];

    public static IReadOnlyList<string> Select(string market) => market == "all" ? All : [market];

    public static IReadOnlyDictionary<string, T> Map<T>(IReadOnlyList<string> markets, Func<string, T> value) =>
        markets.ToDictionary(market => market, value);

    public static decimal? Price(this MarketAmounts amounts, string market) => market switch
    {
        Steam => amounts.Steam,
        CSFloat => amounts.CSFloat,
        Buff => amounts.Buff,
        _ => throw new ArgumentOutOfRangeException(nameof(market))
    };
}
