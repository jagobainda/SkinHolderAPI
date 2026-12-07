namespace SkinHolderAPI.Utils;

public static class Amount
{
    public const decimal Max = 99_999_999.99m;

    public static decimal? Round(decimal? value) => value is { } amount ? Math.Round(amount, 2, MidpointRounding.AwayFromZero) : null;
}
