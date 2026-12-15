namespace Rezerwo.Api.Rooms;

/// <summary>
/// Office booking week: from Monday 06:00 local time (inclusive) to the next Monday 06:00
/// (exclusive), in the office's time zone. Differs on purpose from <see cref="OccupancyWindow"/>,
/// which starts the week at Monday 00:00.
/// </summary>
public static class WeeklyBookingWindow
{
    private const int WeekStartHour = 6;

    public static (DateTime StartUtc, DateTime EndUtc) ForOffice(
        DateTimeOffset now,
        TimeZoneInfo zone
    )
    {
        var local = TimeZoneInfo.ConvertTime(now, zone).DateTime;
        // Monday 00:00-05:59 local still belongs to the previous week.
        var shifted = local.AddHours(-WeekStartHour);
        var sinceMonday = ((int)shifted.DayOfWeek + 6) % 7;
        var startLocal = shifted.Date.AddDays(-sinceMonday).AddHours(WeekStartHour);
        return (
            TimeZoneInfo.ConvertTimeToUtc(startLocal, zone),
            TimeZoneInfo.ConvertTimeToUtc(startLocal.AddDays(7), zone)
        );
    }
}
