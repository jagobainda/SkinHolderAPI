using SkinHolderAPI.Application.Stats;
using SkinHolderAPI.DataService.Stats;

namespace SkinHolderAPI.Tests.Stats;

public class StatsSeriesTests
{
    [Fact]
    public void Drawdown_ReturnsNoEpisodeWhenAllPricedSnapshotsReachThePeak()
    {
        RegistroRow[] rows = [Row(1, 100), Row(2, 100), Row(3, 0), Row(4, 125)];

        var (series, maximum) = StatsPerformance.Drawdown(rows, StatsMarkets.Steam, null);

        Assert.Equal([1L, 2L, 4L], series.Select(point => point.Registro.RegistroId));
        Assert.All(series, point => Assert.Equal(0m, point.Change.Percent));
        Assert.Null(maximum);
    }

    [Fact]
    public void Drawdown_PicksWorstPercentageEpisodeAndKeepsItsFirstRecovery()
    {
        RegistroRow[] rows = [Row(1, 100), Row(2, 80), Row(3, 100), Row(4, 200), Row(5, 140), Row(6, 200), Row(7, 400), Row(8, 320)];

        var (_, maximum) = StatsPerformance.Drawdown(rows, StatsMarkets.Steam, null);

        Assert.NotNull(maximum);
        Assert.Equal(-30m, maximum.Change.Percent);
        Assert.Equal((4L, 5L, 6L), (maximum.Peak.RegistroId, maximum.Valley.RegistroId, maximum.Recovery?.RegistroId));
    }

    [Fact]
    public void Drawdown_TracksPartialRecoveryAndFullRecoveryAcrossMissingValues()
    {
        RegistroRow[] rows = [Row(1, 200), Row(2, 180), Row(3, 0), Row(4, 150), Row(5, 170), Row(6, 200), Row(7, 190)];
        var (series, maximum) = StatsPerformance.Drawdown(rows, StatsMarkets.Steam, null);

        Assert.Equal([1L, 2L, 4L, 5L, 6L, 7L], series.Select(point => point.Registro.RegistroId));
        Assert.NotNull(maximum);
        Assert.Equal(1, maximum.Peak.RegistroId);
        Assert.Equal(4, maximum.Valley.RegistroId);
        Assert.Equal(6, maximum.Recovery?.RegistroId);
        Assert.Equal(-50m, maximum.Change.Absolute);
        Assert.Equal(-25m, maximum.Change.Percent);
    }

    [Fact]
    public void Drawdown_FindsIntraperiodDeclineEvenIfSeriesDisplaysOnlyClosingSnapshots()
    {
        RegistroRow[] rows = [Row(1, 100), Row(2, 50), Row(3, 60)];
        var (series, maximum) = StatsPerformance.Drawdown(rows, StatsMarkets.Steam, new HashSet<long> { 3 });

        Assert.Equal(-40m, Assert.Single(series).Change.Percent);
        Assert.NotNull(maximum);
        Assert.Equal(-50m, maximum.Change.Percent);
        Assert.Null(maximum.Recovery);
    }

    [Fact]
    public void PeriodReturns_UseLastSnapshotPerMadridDayWithoutBridgingMissingPeriods()
    {
        RegistroRow[] rows =
        [
            Row(1, 80),
            Row(1, 100) with { Id = 11, Date = new DateTime(2026, 6, 1, 23, 58, 0) },
            Row(2, 110),
            Row(3, 0),
            Row(4, 105),
            Row(6, 80),
            Row(7, 72)
        ];

        var result = StatsPerformance.ByPeriod(StatsSeries.PeriodCloses(rows, "day"), "day", StatsMarkets.Steam);

        Assert.Equal([null, 10m, null, null, null, -10m], result.Periods.Select(period => period.Change?.Percent));
        Assert.Equal(TimeSpan.FromHours(2), result.Periods[0].PeriodStart.Offset);
        Assert.Equal(11, result.Periods[0].Close.RegistroId);
        Assert.Equal(2, result.Best?.Close.RegistroId);
        Assert.Equal(7, result.Worst?.Close.RegistroId);
        Assert.Equal(10m, result.Volatility);
        Assert.Equal(50m, result.PositivePercent);
    }

    [Fact]
    public void Weeks_StartOnIsoMondaysAndMonthsOnMadridCalendarBoundaries()
    {
        RegistroRow[] rows =
        [
            new(1, new DateTime(2025, 12, 31, 23, 59, 0), new MarketAmounts(200, 0, 0)),
            new(2, new DateTime(2026, 1, 4, 23, 59, 0), new MarketAmounts(100, 0, 0)),
            new(3, new DateTime(2026, 1, 5, 0, 1, 0), new MarketAmounts(150, 0, 0)),
            new(4, new DateTime(2026, 2, 4, 0, 1, 0), new MarketAmounts(180, 0, 0))
        ];

        var weeks = StatsPerformance.ByPeriod(StatsSeries.PeriodCloses(rows, "week"), "week", StatsMarkets.Steam);
        var months = StatsPerformance.ByPeriod(StatsSeries.PeriodCloses(rows, "month"), "month", StatsMarkets.Steam);

        Assert.Equal(new DateTimeOffset(2025, 12, 29, 0, 0, 0, TimeSpan.FromHours(1)), weeks.Periods[0].PeriodStart);
        Assert.Equal(2, weeks.Periods[0].Close.RegistroId);
        Assert.Equal(50m, weeks.Periods[1].Change?.Percent);
        Assert.Null(weeks.Periods[2].Change);
        Assert.Equal([null, -25m, 20m], months.Periods.Select(period => period.Change?.Percent));
    }

    [Fact]
    public void Volatility_UsesPopulationVarianceAndRequiresTwoReturns()
    {
        Assert.Equal(2m, StatsPerformance.Volatility([2m, 6m]));
        Assert.Equal(0m, StatsPerformance.Volatility([2m, 2m]));
        Assert.Null(StatsPerformance.Volatility([2m]));
        Assert.Null(StatsPerformance.Volatility([]));
    }

    [Fact]
    public void Streaks_ResetOnFlatOrMissingReturns()
    {
        var streaks = StatsPerformance.Streaks([5, 3, 0, 2, -1, -2, -3, null, -1, -2]);

        Assert.Equal(2, streaks.LongestPositive);
        Assert.Equal(3, streaks.LongestNegative);
        Assert.Equal(-2, streaks.Current);
        Assert.Equal(0, StatsPerformance.Streaks([5, 0]).Current);
    }

    [Fact]
    public void Baselines_ChooseLatestAtOrBeforeCutoffWithoutReusingCurrentSnapshot()
    {
        RegistroRow[] rows =
        [
            Row(1, 100),
            Row(2, 150),
            Row(2, 160) with { Id = 21 },
            Row(3, 0),
            Row(9, 200)
        ];
        var baselines = StatsSeries.Baselines(rows);
        var current = rows[^1];

        Assert.Equal(21, baselines["7d"]?.Id);
        Assert.Equal(25m, StatsSeries.PortfolioChange(current, baselines["7d"], [StatsMarkets.Steam])?.Markets[StatsMarkets.Steam]?.Percent);
        Assert.Null(StatsSeries.PortfolioChange(current, baselines["previous"], [StatsMarkets.Steam])?.Markets[StatsMarkets.Steam]);
        Assert.Equal(1, baselines["total"]?.Id);
        Assert.Null(baselines["30d"]);
        Assert.Null(StatsSeries.Baselines([current])["7d"]);
    }

    [Fact]
    public void Activity_MeasuresElapsedTimeAcrossMadridClockChange()
    {
        RegistroRow[] rows =
        [
            new(1, new DateTime(2026, 3, 29, 1, 30, 0), new MarketAmounts(0, 0, 0)),
            new(2, new DateTime(2026, 3, 29, 3, 30, 0), new MarketAmounts(0, 0, 0))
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
        var result = StatsActivity.Build(new[] { Row(1, 0) }.Take(count).ToArray(), [], DateTime.UtcNow);

        Assert.Equal(count, result.Months.Sum(point => point.Count));
        Assert.Equal(count, result.Days.Sum(point => point.Count));
        Assert.Null(result.AverageIntervalHours);
        Assert.Null(result.LongestGap);
    }

    [Fact]
    public void Activity_MadridAutumnTransitionAddsOneElapsedHour()
    {
        var first = Row(1, 0) with { Date = new DateTime(2026, 10, 25, 0, 0, 0) };
        var second = Row(2, 0) with { Date = first.Date.AddDays(1) };

        var result = StatsActivity.Build([first, second], [], DateTime.UtcNow);

        Assert.Equal(25m, result.AverageIntervalHours);
        Assert.NotNull(result.LongestGap);
        Assert.Equal(25m, result.LongestGap.Hours);
        Assert.Equal(TimeSpan.FromHours(2), result.LongestGap.From.Date.Offset);
        Assert.Equal(TimeSpan.FromHours(1), result.LongestGap.To.Date.Offset);
        Assert.Equal(2, Assert.Single(result.Months).Count);
    }

    private static RegistroRow Row(int day, decimal value) => new(day, new DateTime(2026, 6, day, 12, 0, 0), new MarketAmounts(value, 0, 0));
}
