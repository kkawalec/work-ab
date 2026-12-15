using System.Globalization;
using System.Text.Json;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rezerwo.Api.Infrastructure;
using Rezerwo.Finance.Weeks;

namespace Rezerwo.Api.Rooms;

[ApiController, Route("rooms")]
public class RoomsController(Db db, TimeProvider time) : ControllerBase
{
    [HttpGet]
    public async Task<IEnumerable<Room>> List(
        [FromQuery] int? officeId,
        [FromQuery] string? equipment
    )
    {
        await using var c = db.Open();
        var rows = await c.QueryAsync<RoomRow>(
            "SELECT r.id,r.office_id,r.name,r.capacity,r.hourly_rate_minor,r.equipment,r.is_active,"
                + "o.time_zone FROM rooms r LEFT JOIN offices o ON o.id=r.office_id "
                + "WHERE (@officeId IS NULL OR r.office_id=@officeId) AND r.is_active=1",
            new { officeId }
        );
        var rooms = rows.Select(r => new
            {
                r,
                Equipment = JsonSerializer.Deserialize<string[]>(r.equipment ?? "[]")
                    ?? Array.Empty<string>(),
            })
            .Where(r =>
                equipment is null
                || r.Equipment.Contains(equipment, StringComparer.OrdinalIgnoreCase)
            )
            .ToList();

        var counts = new Dictionary<int, int>();
        var now = time.GetUtcNow();
        foreach (
            var office in rooms
                .Select(r => r.r)
                .Where(r => r.time_zone is not null && CanSeeWeeklyCount(r.office_id))
                .GroupBy(r => (r.office_id, r.time_zone))
        )
        {
            var (start, end) = WeeklyBookingWindow.ForOffice(
                now,
                TimeZoneInfo.FindSystemTimeZoneById(office.Key.time_zone!)
            );
            var roomIds = office.Select(r => r.id).ToArray();
            // Read untyped rows: on an empty result Microsoft.Data.Sqlite cannot infer the
            // COUNT(*) column type, so a typed projection would fail to materialize.
            foreach (
                IDictionary<string, object> row in await c.QueryAsync(
                    "SELECT room_id,COUNT(*) n FROM bookings WHERE status='confirmed' "
                        + "AND starts_at_utc >= @start AND starts_at_utc < @end "
                        + "AND room_id IN @roomIds GROUP BY room_id",
                    new { start, end, roomIds }
                )
            )
                counts[Convert.ToInt32(row["room_id"], CultureInfo.InvariantCulture)] =
                    Convert.ToInt32(row["n"], CultureInfo.InvariantCulture);
            foreach (var id in roomIds)
                counts.TryAdd(id, 0);
        }

        return rooms.Select(r => new Room(
            r.r.id,
            r.r.office_id,
            r.r.name,
            r.r.capacity,
            r.r.hourly_rate_minor,
            r.Equipment.Length > 0 ? r.Equipment : null,
            r.r.is_active != 0,
            counts.TryGetValue(r.r.id, out var count) ? count : null
        ));
    }

    // Weekly counts are visible to administrators and to the manager of the room's office.
    private bool CanSeeWeeklyCount(int officeId) =>
        User.IsInRole("admin")
        || User.IsInRole("office_manager")
            && int.TryParse(User.FindFirst("office_id")?.Value, out var ownOffice)
            && ownOffice == officeId;

    [HttpGet("{id:int}/availability")]
    public async Task<IActionResult> Availability(int id, [FromQuery] DateOnly date)
    {
        await using var c = db.Open();
        var zoneId = await c.ExecuteScalarAsync<string>(
            "SELECT o.time_zone FROM rooms r JOIN offices o ON o.id=r.office_id WHERE r.id=@id",
            new { id }
        );
        if (zoneId is null)
            return new NotFoundResult();
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        var localStart = new DateTimeOffset(
            date.ToDateTime(TimeOnly.MinValue),
            zone.GetUtcOffset(date.ToDateTime(TimeOnly.MinValue))
        ).ToUniversalTime();
        var day = FinanceWeek.LocalDay(localStart, zone);
        var localEnd = FinanceWeek.FollowingMidnightUtc(day, zone);
        var rows = await c.QueryAsync<object>(
            "SELECT starts_at_utc startsAtUtc,ends_at_utc endsAtUtc FROM bookings "
                + "WHERE room_id=@id AND status='confirmed' AND starts_at_utc < @end "
                + "AND ends_at_utc > @start ORDER BY starts_at_utc",
            new
            {
                id,
                start = localStart.UtcDateTime,
                end = localEnd.UtcDateTime,
            }
        );
        return Ok(rows);
    }
}

file sealed record RoomRow(
    int id,
    int office_id,
    string name,
    int capacity,
    int hourly_rate_minor,
    string? equipment,
    int is_active,
    string? time_zone
);
