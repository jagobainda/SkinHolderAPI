using SkinHolderAPI.Application.Stats;
using SkinHolderAPI.DataService.Stats;

namespace SkinHolderAPI.Tests.Stats;

public class StatsSeriesTests
{
    [Fact]
    public void Baselines_ChooseLatestAtOrBeforeCutoffWithoutReusingCurrentSnapshot()
    {
        RegistroRow[] rows =
        [
            Row(1, 100),
            Row(2, 150),
            Row(2, 160) with { Id = 21 },
            Row(3, null),
            Row(9, 200)
        ];
        var baselines = StatsSeries.Baselines(rows);
        var current = rows[^1];

        Assert.Equal(["7d", "30d", "1y"], baselines.Keys);
        var week = Assert.IsType<RegistroRow>(baselines["7d"]);
        Assert.Equal(21, week.Id);
        Assert.Equal(25m, StatsSeries.MarketChanges(current, week, [StatsMarkets.Steam])[StatsMarkets.Steam]?.Percent);
        Assert.Null(StatsSeries.MarketChanges(current, rows[^2], [StatsMarkets.Steam])[StatsMarkets.Steam]);
        Assert.Null(baselines["30d"]);
        Assert.Null(baselines["1y"]);
        Assert.Null(StatsSeries.Baselines([current])["7d"]);
    }

    [Fact]
    public void Activity_MeasuresElapsedTimeAcrossMadridClockChange()
    {
        RegistroRow[] rows =
        [
            new(1, new DateTime(2026, 3, 29, 1, 30, 0), new MarketAmounts(null, null, null)),
            new(2, new DateTime(2026, 3, 29, 3, 30, 0), new MarketAmounts(null, null, null))
        ];

        var result = StatsActivity.Build(rows, [], DateTime.UtcNow);

        Assert.Equal(1m, result.AverageIntervalHours);
        Assert.Equal(1m, result.LongestGap?.Hours);
        Assert.Equal(2, Assert.Single(result.Days).Count);
        Assert.Empty(result.Sessions.ByClient);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Activity_HasNoIntervalsWithFewerThanTwoSnapshots(int count)
    {
        var result = StatsActivity.Build(new[] { Row(1, null) }.Take(count).ToArray(), [], DateTime.UtcNow);

        Assert.Equal(count, result.Months.Sum(point => point.Count));
        Assert.Equal(count, result.Days.Sum(point => point.Count));
        Assert.Null(result.AverageIntervalHours);
        Assert.Null(result.LongestGap);
    }

    [Fact]
    public void Activity_MadridAutumnTransitionAddsOneElapsedHour()
    {
        var first = Row(1, null) with { Date = new DateTime(2026, 10, 25, 0, 0, 0) };
        var second = Row(2, null) with { Date = first.Date.AddDays(1) };

        var result = StatsActivity.Build([first, second], [], DateTime.UtcNow);

        Assert.Equal(25m, result.AverageIntervalHours);
        Assert.NotNull(result.LongestGap);
        Assert.Equal(25m, result.LongestGap.Hours);
        Assert.Equal(TimeSpan.FromHours(2), result.LongestGap.From.Date.Offset);
        Assert.Equal(TimeSpan.FromHours(1), result.LongestGap.To.Date.Offset);
        Assert.Equal(2, Assert.Single(result.Months).Count);
    }

    private static RegistroRow Row(int day, decimal? value) => new(day, new DateTime(2026, 6, day, 12, 0, 0), new MarketAmounts(value, null, null));
}
