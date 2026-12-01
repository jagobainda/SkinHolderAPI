using SkinHolderAPI.DataService.Stats;
using SkinHolderAPI.DTOs.Stats;

namespace SkinHolderAPI.Application.Stats;

public static class StatsActivity
{
    public static ActivityDto Build(IReadOnlyList<RegistroRow> rows)
    {
        ActivityBucketDto[] CountBy(string granularity) => rows
            .GroupBy(row => StatsSeries.Bucket(row.Date, granularity))
            .Select(group => new ActivityBucketDto(StatsSeries.Midnight(group.Key), group.Count()))
            .ToArray();

        var intervalHours = 0m;
        ActivityGapDto? longest = null;
        if (rows.Count > 1)
        {
            var previous = rows[0].Point();
            foreach (var row in rows.Skip(1))
            {
                var current = row.Point();
                var hours = (decimal)(current.Date - previous.Date).Ticks / TimeSpan.TicksPerHour;
                if (longest == null || hours > longest.Hours)
                    longest = new ActivityGapDto(previous, current, hours);
                intervalHours += hours;
                previous = current;
            }
        }

        return new ActivityDto(CountBy("month"), CountBy("day"), rows.Count > 1 ? intervalHours / (rows.Count - 1) : null, longest, null);
    }
}
