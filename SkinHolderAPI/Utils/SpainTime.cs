namespace SkinHolderAPI.Utils;

public static class SpainTime
{
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid");

    public static DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Zone);

    public static DateTimeOffset ToOffset(DateTime spainTime) => new(DateTime.SpecifyKind(spainTime, DateTimeKind.Unspecified), Zone.GetUtcOffset(spainTime));
}
