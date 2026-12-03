using SkinHolderAPI.DataService.Stats;
using SkinHolderAPI.DTOs.Stats;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.Application.Stats;

public static class StatsSeries
{
    public static RegistroPointDto Point(this RegistroRow row) => new(row.Id, SpainTime.ToOffset(row.Date));

    public static RegistroPointDto Point(this PriceRow row) => new(row.RegistroId, SpainTime.ToOffset(row.Date));

    public static DateTimeOffset Midnight(DateOnly day) => SpainTime.ToOffset(day.ToDateTime(TimeOnly.MinValue));

    public static decimal? Percent(decimal? value, decimal? baseline) => baseline is null or 0 ? null : value / baseline * 100m;

    public static ChangeDto? Change(decimal? current, decimal? baseline)
    {
        if (current is not { } last || baseline is not { } first) return null;
        return new ChangeDto(last - first, Percent(last - first, first));
    }

    public static IReadOnlyDictionary<string, ChangeDto?> MarketChanges(RegistroRow current, RegistroRow baseline, IReadOnlyList<string> markets) =>
        StatsMarkets.Map(markets, market => Change(current.Totals.Price(market), baseline.Totals.Price(market)));

    public static IReadOnlyDictionary<string, RegistroRow?> Baselines(IReadOnlyList<RegistroRow> rows) =>
        new Dictionary<string, RegistroRow?>
        {
            ["7d"] = FindBaseline(rows, "7d"),
            ["30d"] = FindBaseline(rows, "30d"),
            ["1y"] = FindBaseline(rows, "1y")
        };

    public static DateTime PeriodCutoff(DateTime latest, string period) => period switch
    {
        "1d" => latest.AddDays(-1),
        "7d" => latest.AddDays(-7),
        "30d" => latest.AddDays(-30),
        "90d" => latest.AddDays(-90),
        "1y" => latest.AddYears(-1),
        _ => throw new ArgumentOutOfRangeException(nameof(period))
    };

    private static RegistroRow? FindBaseline(IReadOnlyList<RegistroRow> rows, string period)
    {
        if (rows.Count < 2) return null;

        var cutoff = PeriodCutoff(rows[^1].Date, period);
        var low = 0;
        var high = rows.Count - 1;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (rows[middle].Date <= cutoff)
                low = middle + 1;
            else
                high = middle;
        }

        return low == 0 ? null : rows[low - 1];
    }

    public static DateOnly Bucket(DateTime date, string granularity)
    {
        var day = DateOnly.FromDateTime(date);
        return granularity switch
        {
            "month" => new DateOnly(day.Year, day.Month, 1),
            _ => day
        };
    }
}
