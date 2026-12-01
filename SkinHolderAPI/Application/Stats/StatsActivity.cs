using SkinHolderAPI.DataService.Stats;
using SkinHolderAPI.DTOs.Stats;
using SkinHolderAPI.Utils;

namespace SkinHolderAPI.Application.Stats;

public static class StatsActivity
{
    public static ActivityDto Build(IReadOnlyList<RegistroRow> rows, IReadOnlyList<SessionActivityRow> sessions, DateTime now)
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

        return new ActivityDto(CountBy("month"), CountBy("day"), rows.Count > 1 ? intervalHours / (rows.Count - 1) : null,
            longest, BuildSessions(sessions, now));
    }

    private static SessionActivityDto BuildSessions(IReadOnlyList<SessionActivityRow> sessions, DateTime now)
    {
        SessionActivityGroupDto Summarize(string client, string? device, IEnumerable<SessionActivityRow> group) =>
            new(client, device, group.Count(), MadridTime(group.Min(row => row.CreatedAt)), MadridTime(group.Max(row => row.CreatedAt)),
                MadridTime(group.Max(row => row.LastUsedAt)), group.Count(row => row.RevokedAt is null && row.ExpiresAt > now));

        var byClient = sessions.GroupBy(row => row.Client)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => Summarize(group.Key, null, group)).ToArray();
        var byDevice = sessions.GroupBy(row => (row.Client, row.Device))
            .OrderBy(group => group.Key.Client, StringComparer.Ordinal).ThenBy(group => group.Key.Device, StringComparer.Ordinal)
            .Select(group => Summarize(group.Key.Client, group.Key.Device, group)).ToArray();
        var months = sessions.GroupBy(row => StatsSeries.Bucket(MadridTime(row.CreatedAt).DateTime, "month"))
            .OrderBy(group => group.Key).Select(group => new ActivityBucketDto(StatsSeries.Midnight(group.Key), group.Count())).ToArray();

        return new SessionActivityDto(byDevice, byClient, months);
    }

    private static DateTimeOffset MadridTime(DateTime utc) => TimeZoneInfo.ConvertTime(new DateTimeOffset(utc.AsUtc()), SpainTime.Zone);
}
