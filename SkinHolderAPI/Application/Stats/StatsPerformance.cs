using SkinHolderAPI.DataService.Stats;
using SkinHolderAPI.DTOs.Stats;

namespace SkinHolderAPI.Application.Stats;

public static class StatsPerformance
{
    public static (IReadOnlyList<DrawdownPointDto> Series, DrawdownEpisodeDto? Maximum) Drawdown(
        IReadOnlyList<RegistroRow> rows, string market, IReadOnlySet<long>? displayed)
    {
        var series = new List<DrawdownPointDto>();
        PriceExtremeDto? peak = null;
        DrawdownEpisodeDto? maximum = null;
        foreach (var row in rows)
        {
            if (row.Totals.Price(market) is not { } value) continue;

            var point = row.Point();
            if (peak == null || value >= peak.Value)
                peak = new PriceExtremeDto(point, value);

            var change = StatsSeries.Change(value, peak.Value)!;
            if (displayed == null || displayed.Contains(row.Id))
                series.Add(new DrawdownPointDto(point, change));

            if (change.Percent < (maximum?.Change.Percent ?? 0))
                maximum = new DrawdownEpisodeDto(peak.Registro, point, null, change);
            else if (maximum is { Recovery: null } episode && change.Absolute == 0)
                maximum = episode with { Recovery = point };
        }

        return (series, maximum);
    }

    public static PeriodPerformanceDto ByPeriod(IEnumerable<(DateOnly Start, RegistroRow Close)> closes, string granularity, string market)
    {
        var periods = new List<PeriodReturnDto>();
        (DateOnly Start, decimal? Value)? previous = null;
        foreach (var (start, close) in closes)
        {
            var value = close.Totals.Price(market);
            var change = previous is { } baseline && Adjacent(baseline.Start, start, granularity)
                ? StatsSeries.Change(value, baseline.Value)
                : null;
            periods.Add(new PeriodReturnDto(StatsSeries.Midnight(start), close.Point(), change));
            previous = (start, value);
        }

        var observed = periods.Where(period => period.Change?.Percent != null).ToArray();
        var values = observed.Select(period => period.Change!.Percent!.Value).ToArray();
        return new PeriodPerformanceDto(periods,
            observed.MaxBy(period => period.Change!.Percent), observed.MinBy(period => period.Change!.Percent),
            Volatility(values), StatsSeries.Percent(values.Count(value => value > 0), values.Length),
            Streaks(periods.Select(period => period.Change?.Percent)));
    }

    public static decimal? Volatility(IReadOnlyList<decimal> returns)
    {
        if (returns.Count < 2) return null;

        var mean = returns.Average();
        var variance = returns.Average(value => (value - mean) * (value - mean));
        return (decimal)Math.Sqrt((double)variance);
    }

    public static StreaksDto Streaks(IEnumerable<decimal?> returns)
    {
        var positive = 0;
        var negative = 0;
        var current = 0;
        foreach (var value in returns)
        {
            current = value switch
            {
                > 0 => Math.Max(current, 0) + 1,
                < 0 => Math.Min(current, 0) - 1,
                _ => 0
            };
            positive = Math.Max(positive, current);
            negative = Math.Max(negative, -current);
        }

        return new StreaksDto(positive, negative, current);
    }

    private static bool Adjacent(DateOnly previous, DateOnly current, string granularity) => granularity switch
    {
        "month" => ((current.Year - previous.Year) * 12) + current.Month - previous.Month == 1,
        "week" => current.DayNumber - previous.DayNumber == 7,
        _ => current.DayNumber - previous.DayNumber == 1
    };
}
