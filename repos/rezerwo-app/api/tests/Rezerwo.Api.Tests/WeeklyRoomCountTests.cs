using System.Net;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Rezerwo.Api.Infrastructure;
using Rezerwo.Api.Rooms;

namespace Rezerwo.Api.Tests;

[TestFixture]
public sealed class WeeklyRoomCountTests
{
    private const string Employee = "1";
    private const string WarsawManager = "7";
    private const string LisbonManager = "8";
    private const string Admin = "9";

    // Warsaw week: 2026-11-23T05:00Z .. 2026-11-30T05:00Z, Lisbon week: 06:00Z .. 06:00Z.
    private static readonly DateTimeOffset Wednesday = DateTimeOffset.Parse("2026-11-25T12:00:00Z");

    private static readonly Dictionary<int, int?> AdminCounts = new()
    {
        [1] = 1,
        [2] = 0,
        [3] = 0,
        [4] = 0,
        [5] = 0,
        [7] = 2,
        [8] = 0,
        [9] = 0,
    };

    [Test]
    public async Task Admin_gets_counts_for_all_active_rooms()
    {
        using var app = await StartAsync(Wednesday);
        using var client = app.CreateClient();

        Assert.That(await CountsAsync(client, "/rooms", Admin), Is.EqualTo(AdminCounts));
    }

    [Test]
    public async Task Response_room_keys_include_weekly_booking_count()
    {
        using var app = await StartAsync(Wednesday);
        using var client = app.CreateClient();

        var rooms = await RoomsAsync(client, "/rooms", Admin);
        foreach (var room in rooms)
            Assert.That(
                room.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal),
                Is.EqualTo(
                    new[]
                    {
                        "capacity",
                        "equipment",
                        "hourly_rate_minor",
                        "id",
                        "is_active",
                        "name",
                        "office_id",
                        "weekly_booking_count",
                    }
                )
            );
    }

    [Test]
    public async Task Warsaw_manager_gets_counts_only_for_own_office()
    {
        using var app = await StartAsync(Wednesday);
        using var client = app.CreateClient();

        Assert.That(
            await CountsAsync(client, "/rooms", WarsawManager),
            Is.EqualTo(
                new Dictionary<int, int?>
                {
                    [1] = 1,
                    [2] = 0,
                    [3] = 0,
                    [4] = 0,
                    [5] = 0,
                    [7] = null,
                    [8] = null,
                    [9] = null,
                }
            )
        );
    }

    [Test]
    public async Task Lisbon_manager_gets_counts_only_for_own_office()
    {
        using var app = await StartAsync(Wednesday);
        using var client = app.CreateClient();

        Assert.That(
            await CountsAsync(client, "/rooms", LisbonManager),
            Is.EqualTo(
                new Dictionary<int, int?>
                {
                    [1] = null,
                    [2] = null,
                    [3] = null,
                    [4] = null,
                    [5] = null,
                    [7] = 2,
                    [8] = 0,
                    [9] = 0,
                }
            )
        );
    }

    [TestCase(Employee)]
    [TestCase(null)]
    [TestCase("abc")]
    [TestCase("999")]
    public async Task Other_callers_get_null_counts_with_key_present(string? userId)
    {
        using var app = await StartAsync(Wednesday);
        using var client = app.CreateClient();

        var rooms = await RoomsAsync(client, "/rooms", userId);
        Assert.That(
            rooms.Select(r => r.GetProperty("id").GetInt32()),
            Is.EqualTo(AdminCounts.Keys)
        );
        foreach (var room in rooms)
        {
            Assert.That(room.TryGetProperty("weekly_booking_count", out var count), Is.True);
            Assert.That(count.ValueKind, Is.EqualTo(JsonValueKind.Null));
        }
    }

    [Test]
    public async Task Office_filter_keeps_counts()
    {
        using var app = await StartAsync(Wednesday);
        using var client = app.CreateClient();

        Assert.That(
            await CountsAsync(client, "/rooms?officeId=2", Admin),
            Is.EqualTo(new Dictionary<int, int?> { [7] = 2, [8] = 0, [9] = 0 })
        );
    }

    [Test]
    public async Task Warsaw_manager_filtering_lisbon_office_gets_nulls()
    {
        using var app = await StartAsync(Wednesday);
        using var client = app.CreateClient();

        Assert.That(
            await CountsAsync(client, "/rooms?officeId=2", WarsawManager),
            Is.EqualTo(new Dictionary<int, int?> { [7] = null, [8] = null, [9] = null })
        );
    }

    [Test]
    public async Task Equipment_filter_is_case_insensitive_and_keeps_counts()
    {
        using var app = await StartAsync(Wednesday);
        using var client = app.CreateClient();

        Assert.That(
            await CountsAsync(client, "/rooms?equipment=PROJEKTOR", Admin),
            Is.EqualTo(new Dictionary<int, int?> { [1] = 1, [7] = 2 })
        );
    }

    [Test]
    public async Task Office_and_equipment_filters_combine()
    {
        using var app = await StartAsync(Wednesday);
        using var client = app.CreateClient();

        Assert.That(
            await CountsAsync(client, "/rooms?officeId=1&equipment=wideokonferencja", Admin),
            Is.EqualTo(new Dictionary<int, int?> { [1] = 1, [2] = 0, [4] = 0 })
        );
    }

    [Test]
    public async Task Inactive_room_with_booking_this_week_is_not_listed()
    {
        using var app = await StartAsync(Wednesday);
        using var client = app.CreateClient();

        var ids = (await CountsAsync(client, "/rooms", Admin)).Keys;
        Assert.That(ids, Does.Not.Contain(6));
    }

    [Test]
    public async Task Week_changes_at_monday_six_in_office_time_zone()
    {
        using var app = await StartAsync(DateTimeOffset.Parse("2026-11-30T04:59:59Z"));
        using var client = app.CreateClient();

        // Monday 05:59:59 in Warsaw: still the week of 23 November.
        Assert.That(await CountsAsync(client, "/rooms", Admin), Is.EqualTo(AdminCounts));

        // Monday 06:00:00 in Warsaw (05:00 in Lisbon): Warsaw moves to the week of 30 November,
        // which contains the 06:00 test booking and four seeded bookings per room 1-5 (2-6 December).
        // Lisbon still counts the week of 23 November.
        app.Clock.AdjustTime(DateTimeOffset.Parse("2026-11-30T05:00:00Z"));
        Assert.That(
            await CountsAsync(client, "/rooms", Admin),
            Is.EqualTo(
                new Dictionary<int, int?>
                {
                    [1] = 5,
                    [2] = 4,
                    [3] = 4,
                    [4] = 4,
                    [5] = 4,
                    [7] = 2,
                    [8] = 0,
                    [9] = 0,
                }
            )
        );
    }

    [Test]
    public async Task Availability_response_has_no_weekly_count()
    {
        using var app = await StartAsync(Wednesday);
        using var client = app.CreateClient();

        using var response = await client.GetAsync("/rooms/1/availability?date=2026-11-23");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var body = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
        Assert.That(body.ValueKind, Is.EqualTo(JsonValueKind.Array));
        Assert.That(body.GetArrayLength(), Is.GreaterThan(0));
        foreach (var slot in body.EnumerateArray())
            Assert.That(slot.TryGetProperty("weekly_booking_count", out _), Is.False);
    }

    // Regression (B1): an office whose current week has no confirmed bookings must yield 0,
    // not a server error.
    [Test]
    public async Task Fresh_seed_gives_zero_for_office_without_bookings_this_week()
    {
        using var app = StartEmpty();
        using var client = app.CreateClient();

        // Default clock 2026-12-01T09:00Z: Warsaw rooms 1-5 have four seeded bookings each
        // on 2-6 December; Lisbon has none this week.
        Assert.That(
            await CountsAsync(client, "/rooms", Admin),
            Is.EqualTo(
                new Dictionary<int, int?>
                {
                    [1] = 4,
                    [2] = 4,
                    [3] = 4,
                    [4] = 4,
                    [5] = 4,
                    [7] = 0,
                    [8] = 0,
                    [9] = 0,
                }
            )
        );
        Assert.That(
            await CountsAsync(client, "/rooms", LisbonManager),
            Is.EqualTo(
                new Dictionary<int, int?>
                {
                    [1] = null,
                    [2] = null,
                    [3] = null,
                    [4] = null,
                    [5] = null,
                    [7] = 0,
                    [8] = 0,
                    [9] = 0,
                }
            )
        );
    }

    [Test]
    public async Task Admin_gets_zero_for_every_room_when_week_is_empty()
    {
        using var app = StartEmpty(Wednesday);
        using var client = app.CreateClient();

        Assert.That(
            await CountsAsync(client, "/rooms", Admin),
            Is.EqualTo(AdminCounts.ToDictionary(kv => kv.Key, _ => (int?)0))
        );
    }

    [Test]
    public async Task Warsaw_manager_gets_zero_in_new_empty_week()
    {
        using var app = StartEmpty(DateTimeOffset.Parse("2026-03-30T04:00:00Z"));
        await InsertBookingAsync(app, 2, "2026-03-25T10:00:00Z", "2026-03-25T11:00:00Z", "confirmed");
        using var client = app.CreateClient();

        Assert.That(
            await CountsAsync(client, "/rooms", WarsawManager),
            Is.EqualTo(
                new Dictionary<int, int?>
                {
                    [1] = 0,
                    [2] = 0,
                    [3] = 0,
                    [4] = 0,
                    [5] = 0,
                    [7] = null,
                    [8] = null,
                    [9] = null,
                }
            )
        );
    }

    [Test]
    public async Task Equipment_filter_gives_zero_for_rooms_without_bookings()
    {
        using var app = StartEmpty(Wednesday);
        using var client = app.CreateClient();

        Assert.That(
            await CountsAsync(client, "/rooms?equipment=Projektor", Admin),
            Is.EqualTo(new Dictionary<int, int?> { [1] = 0, [7] = 0 })
        );
    }

    private static async Task<ApiFactory> StartAsync(DateTimeOffset now)
    {
        var app = StartEmpty(now);
        var bookings = new (int Room, string Start, string End, string Status)[]
        {
            (1, "2026-11-23T04:59:00Z", "2026-11-23T05:29:00Z", "confirmed"), // Mon 05:59 WAW: previous week
            (1, "2026-11-23T05:00:00Z", "2026-11-23T05:30:00Z", "confirmed"), // Mon 06:00 WAW: inclusive start
            (1, "2026-11-30T05:00:00Z", "2026-11-30T05:30:00Z", "confirmed"), // next Mon 06:00 WAW: exclusive end
            (1, "2026-11-23T03:00:00Z", "2026-11-23T07:00:00Z", "confirmed"), // only overlaps the week
            (2, "2026-11-25T10:00:00Z", "2026-11-25T11:00:00Z", "cancelled"), // cancelled
            (6, "2026-11-25T10:00:00Z", "2026-11-25T11:00:00Z", "confirmed"), // inactive room
            (7, "2026-11-23T05:30:00Z", "2026-11-23T06:00:00Z", "confirmed"), // Mon 05:30 LIS: previous week
            (7, "2026-11-23T06:00:00Z", "2026-11-23T06:30:00Z", "confirmed"), // Mon 06:00 LIS: inclusive start
            (7, "2026-11-30T05:30:00Z", "2026-11-30T06:00:00Z", "confirmed"), // next Mon 05:30 LIS: still in week
        };
        foreach (var b in bookings)
            await InsertBookingAsync(app, b.Room, b.Start, b.End, b.Status);
        return app;
    }

    // Starts the host with only the seed data; the seed uses the default clock
    // (2026-12-01T09:00Z) and creates no bookings in the week of 23 November.
    // The clock is moved only after the host has started.
    private static ApiFactory StartEmpty(DateTimeOffset? now = null)
    {
        var app = new ApiFactory();
        using (app.CreateClient()) { }
        if (now is not null)
            app.Clock.AdjustTime(now.Value);
        return app;
    }

    private static async Task InsertBookingAsync(
        ApiFactory app,
        int room,
        string startUtc,
        string endUtc,
        string status
    )
    {
        await using var c = app.Services.GetRequiredService<Db>().Open();
        var start = Utc(startUtc);
        await c.ExecuteAsync(
                "INSERT INTO bookings(room_id,organizer_id,cost_center_id,title,attendees_count,"
                    + "starts_at_utc,ends_at_utc,status,cost_minor,cancellation_fee_minor,"
                    + "created_at_utc,cancelled_at_utc) VALUES(@room,1,1,'REZ-101 test',1,@start,"
                    + "@end,@status,0,0,@created,@cancelled)",
            new
            {
                room,
                start,
                end = Utc(endUtc),
                status,
                created = start.AddDays(-2),
                cancelled = status == "cancelled" ? start.AddHours(-1) : (DateTime?)null,
            }
        );
    }

    private static DateTime Utc(string value) => DateTimeOffset.Parse(value).UtcDateTime;

    private static async Task<JsonElement[]> RoomsAsync(
        HttpClient client,
        string path,
        string? userId
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (userId is not null)
            request.Headers.Add("X-User-Id", userId);
        using var response = await client.SendAsync(request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), path);
        return JsonSerializer.Deserialize<JsonElement[]>(await response.Content.ReadAsStringAsync())!;
    }

    private static async Task<Dictionary<int, int?>> CountsAsync(
        HttpClient client,
        string path,
        string? userId
    )
    {
        var rooms = await RoomsAsync(client, path, userId);
        return rooms.ToDictionary(
            r => r.GetProperty("id").GetInt32(),
            r =>
            {
                var count = r.GetProperty("weekly_booking_count");
                return count.ValueKind == JsonValueKind.Null ? (int?)null : count.GetInt32();
            }
        );
    }
}

[TestFixture]
public sealed class WeeklyBookingWindowTests
{
    private static readonly TimeZoneInfo Warsaw = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");
    private static readonly TimeZoneInfo Lisbon = TimeZoneInfo.FindSystemTimeZoneById("Europe/Lisbon");

    private static TimeZoneInfo Zone(string name) => name == "Warsaw" ? Warsaw : Lisbon;

    [TestCase("Warsaw", "2026-11-25T12:00:00Z", "2026-11-23T05:00:00Z", "2026-11-30T05:00:00Z")]
    [TestCase("Lisbon", "2026-11-25T12:00:00Z", "2026-11-23T06:00:00Z", "2026-11-30T06:00:00Z")]
    // Monday 05:59 local belongs to the previous week; Monday 06:00 starts a new one.
    [TestCase("Warsaw", "2026-11-23T04:59:00Z", "2026-11-16T05:00:00Z", "2026-11-23T05:00:00Z")]
    [TestCase("Warsaw", "2026-11-23T05:00:00Z", "2026-11-23T05:00:00Z", "2026-11-30T05:00:00Z")]
    [TestCase("Lisbon", "2026-11-23T05:59:00Z", "2026-11-16T06:00:00Z", "2026-11-23T06:00:00Z")]
    [TestCase("Lisbon", "2026-11-23T06:00:00Z", "2026-11-23T06:00:00Z", "2026-11-30T06:00:00Z")]
    // Sunday late evening local is still the running week.
    [TestCase("Warsaw", "2026-11-29T22:59:59Z", "2026-11-23T05:00:00Z", "2026-11-30T05:00:00Z")]
    // Monday 06:00 CEST right after the spring change.
    [TestCase("Warsaw", "2026-03-30T04:00:00Z", "2026-03-30T04:00:00Z", "2026-04-06T04:00:00Z")]
    public void Window_starts_monday_six_local(string zone, string now, string start, string end)
    {
        var (startUtc, endUtc) = WeeklyBookingWindow.ForOffice(DateTimeOffset.Parse(now), Zone(zone));

        Assert.That(startUtc, Is.EqualTo(DateTimeOffset.Parse(start).UtcDateTime));
        Assert.That(endUtc, Is.EqualTo(DateTimeOffset.Parse(end).UtcDateTime));
        Assert.That(startUtc.Kind, Is.EqualTo(DateTimeKind.Utc));
        Assert.That(endUtc.Kind, Is.EqualTo(DateTimeKind.Utc));
    }

    // Weeks containing the 2026 DST changes (29 March and 25 October).
    [TestCase("Warsaw", "2026-03-25T12:00:00Z", "2026-03-23T05:00:00Z", "2026-03-30T04:00:00Z", 167)]
    [TestCase("Lisbon", "2026-03-25T12:00:00Z", "2026-03-23T06:00:00Z", "2026-03-30T05:00:00Z", 167)]
    [TestCase("Warsaw", "2026-10-21T12:00:00Z", "2026-10-19T04:00:00Z", "2026-10-26T05:00:00Z", 169)]
    [TestCase("Lisbon", "2026-10-21T12:00:00Z", "2026-10-19T05:00:00Z", "2026-10-26T06:00:00Z", 169)]
    public void Window_spans_dst_change(
        string zone,
        string now,
        string start,
        string end,
        int hours
    )
    {
        var (startUtc, endUtc) = WeeklyBookingWindow.ForOffice(DateTimeOffset.Parse(now), Zone(zone));

        Assert.That(startUtc, Is.EqualTo(DateTimeOffset.Parse(start).UtcDateTime));
        Assert.That(endUtc, Is.EqualTo(DateTimeOffset.Parse(end).UtcDateTime));
        Assert.That((endUtc - startUtc).TotalHours, Is.EqualTo(hours));
    }
}
