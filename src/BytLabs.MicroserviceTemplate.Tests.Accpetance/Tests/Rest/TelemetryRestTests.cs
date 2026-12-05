using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BytLabs.MicroserviceTemplate.Tests.Accpetance.Support;
using FluentAssertions;
using Xunit;

namespace BytLabs.MicroserviceTemplate.Tests.Accpetance.Rest;

// Vehicle-position telemetry over plain REST (/api/vehicles/{id}/positions), on Cassandra next to each
// primary store. Every test uses a fresh vehicle id, so tests never see each other's points.
public abstract class TelemetryRestTestsBase
{
    private readonly MatrixApiFactory _factory;
    protected TelemetryRestTestsBase(MatrixApiFactory factory) => _factory = factory;

    protected static DateTimeOffset T(double minutes) => TelemetryTime.Base.AddMinutes(minutes);

    protected static object Position(DateTimeOffset at, double latitude = 51.5, double longitude = -0.12) =>
        new { timestamp = TelemetryTime.Iso(at), latitude, longitude, speedKph = 42.5, heading = 90.0 };

    protected static async Task<HttpResponseMessage> RecordAsync(HttpClient http, Guid vehicleId, params object[] positions) =>
        await http.PostAsJsonAsync($"/api/vehicles/{vehicleId}/positions", new { positions });

    private static string RangeUrl(Guid vehicleId, DateTimeOffset from, DateTimeOffset to, int? pageSize = null, string? token = null, string? order = null)
    {
        var url = $"/api/vehicles/{vehicleId}/positions?from={Uri.EscapeDataString(TelemetryTime.Iso(from))}&to={Uri.EscapeDataString(TelemetryTime.Iso(to))}";
        if (pageSize != null) url += $"&pageSize={pageSize}";
        if (token != null) url += $"&continuationToken={Uri.EscapeDataString(token)}";
        if (order != null) url += $"&order={order}";
        return url;
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private static List<DateTimeOffset> Timestamps(JsonElement items) =>
        items.EnumerateArray().Select(i => i.GetProperty("timestamp").GetDateTimeOffset()).ToList();

    private HttpClient Client(string tenant = MatrixApiFactory.TenantId) => _factory.CreateTenantClient(tenant);

    [Theory]
    [InlineData("{\"positions\":[{\"latitude\":51.5}]}")]
    [InlineData("{\"positions\":[{\"timestamp\":\"2026-01-01T00:00:00Z\",\"latitude\":51.5}]}")]
    public async Task Position_missing_a_required_field_is_rejected_with_400(string body)
    {
        var response = await Client().PostAsync($"/api/vehicles/{Guid.NewGuid()}/positions",
            new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Record_then_query_range_returns_points_newest_first()
    {
        var http = Client();
        var vehicle = Guid.NewGuid();
        var post = await RecordAsync(http, vehicle, Position(T(0)), Position(T(2)), Position(T(1)));
        (await ReadJsonAsync(post)).GetProperty("recorded").GetInt32().Should().Be(3);

        var page = await ReadJsonAsync(await http.GetAsync(RangeUrl(vehicle, TelemetryTime.WindowFrom, TelemetryTime.WindowTo)));

        Timestamps(page.GetProperty("items")).Should().Equal(T(2), T(1), T(0));
        var first = page.GetProperty("items")[0];
        first.GetProperty("vehicleId").GetGuid().Should().Be(vehicle);
        first.GetProperty("latitude").GetDouble().Should().Be(51.5);
        first.GetProperty("speedKph").GetDouble().Should().Be(42.5);
        page.GetProperty("hasMore").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Re_recording_same_positions_does_not_duplicate()
    {
        var http = Client();
        var vehicle = Guid.NewGuid();
        object[] batch = [Position(T(0)), Position(T(1)), Position(T(2))];

        (await RecordAsync(http, vehicle, batch)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await RecordAsync(http, vehicle, batch)).StatusCode.Should().Be(HttpStatusCode.OK);

        var page = await ReadJsonAsync(await http.GetAsync(RangeUrl(vehicle, TelemetryTime.WindowFrom, TelemetryTime.WindowTo)));
        page.GetProperty("items").GetArrayLength().Should().Be(3);
    }

    [Fact]
    public async Task Paging_with_continuationToken_returns_all_points_once()
    {
        var http = Client();
        var vehicle = Guid.NewGuid();
        // 12 points spread over 3 days (several day buckets), paged 5 at a time.
        var expected = Enumerable.Range(0, 12).Select(i => T(-i * 6 * 60)).ToList();
        (await RecordAsync(http, vehicle, expected.Select(t => Position(t)).ToArray())).StatusCode.Should().Be(HttpStatusCode.OK);

        var seen = new List<DateTimeOffset>();
        string? token = null;
        var pages = 0;
        do
        {
            var page = await ReadJsonAsync(await http.GetAsync(RangeUrl(vehicle, TelemetryTime.WindowFrom, TelemetryTime.WindowTo, 5, token)));
            page.GetProperty("items").GetArrayLength().Should().BeLessThanOrEqualTo(5);
            seen.AddRange(Timestamps(page.GetProperty("items")));
            token = page.GetProperty("continuationToken").GetString();
            page.GetProperty("hasMore").GetBoolean().Should().Be(token != null);
        }
        while (token != null && ++pages < 50);

        seen.Should().Equal(expected.OrderByDescending(t => t));
    }

    [Fact]
    public async Task Latest_returns_most_recent_position()
    {
        var http = Client();
        var vehicle = Guid.NewGuid();
        (await RecordAsync(http, vehicle, Position(T(-30), 10), Position(T(0), 30), Position(T(-10), 20)))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var latest = await ReadJsonAsync(await http.GetAsync($"/api/vehicles/{vehicle}/positions/latest"));
        latest.GetArrayLength().Should().Be(1);
        latest[0].GetProperty("timestamp").GetDateTimeOffset().Should().Be(T(0));
        latest[0].GetProperty("latitude").GetDouble().Should().Be(30);

        var two = await ReadJsonAsync(await http.GetAsync($"/api/vehicles/{vehicle}/positions/latest?count=2"));
        Timestamps(two).Should().Equal(T(0), T(-10));
    }

    [Fact]
    public async Task Unknown_vehicle_returns_empty_page_with_null_token()
    {
        var response = await Client().GetAsync(RangeUrl(Guid.NewGuid(), TelemetryTime.WindowFrom, TelemetryTime.WindowTo));

        var page = await ReadJsonAsync(response);
        page.GetProperty("items").GetArrayLength().Should().Be(0);
        page.GetProperty("continuationToken").ValueKind.Should().Be(JsonValueKind.Null);
        page.GetProperty("hasMore").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Reversed_range_returns_400_or_ValidationError()
    {
        var response = await Client().GetAsync(RangeUrl(Guid.NewGuid(), TelemetryTime.WindowTo, TelemetryTime.WindowFrom));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("'From' must be before 'To'.");
    }

    [Fact]
    public async Task Page_size_over_5000_returns_400_or_ValidationError()
    {
        var response = await Client().GetAsync(RangeUrl(Guid.NewGuid(), TelemetryTime.WindowFrom, TelemetryTime.WindowTo, 5001));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("PageSize");
    }

    [Fact]
    public async Task Non_utc_timestamps_read_back_as_same_instant_in_utc()
    {
        var http = Client();
        var vehicle = Guid.NewGuid();
        var instant = T(0);
        var india = instant.ToOffset(TimeSpan.FromHours(5.5));
        TelemetryTime.Iso(india).Should().EndWith("+05:30");

        (await RecordAsync(http, vehicle, Position(india))).StatusCode.Should().Be(HttpStatusCode.OK);

        var page = await ReadJsonAsync(await http.GetAsync(RangeUrl(vehicle, TelemetryTime.WindowFrom, TelemetryTime.WindowTo)));
        var read = page.GetProperty("items")[0].GetProperty("timestamp").GetDateTimeOffset();
        read.Should().Be(instant);
        read.Offset.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public async Task Tenant_default_cannot_see_tenant_Test_positions()
    {
        var vehicle = Guid.NewGuid();
        (await RecordAsync(Client(), vehicle, Position(T(0)))).StatusCode.Should().Be(HttpStatusCode.OK);

        var other = await ReadJsonAsync(await Client(MatrixApiFactory.OtherTenantId)
            .GetAsync(RangeUrl(vehicle, TelemetryTime.WindowFrom, TelemetryTime.WindowTo)));
        other.GetProperty("items").GetArrayLength().Should().Be(0);

        var own = await ReadJsonAsync(await Client().GetAsync(RangeUrl(vehicle, TelemetryTime.WindowFrom, TelemetryTime.WindowTo)));
        own.GetProperty("items").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Unknown_tenant_is_rejected()
    {
        var vehicle = Guid.NewGuid();
        var response = await RecordAsync(Client("not-a-telemetry-tenant"), vehicle, Position(T(0)));

        response.IsSuccessStatusCode.Should().BeFalse();
        var own = await ReadJsonAsync(await Client().GetAsync(RangeUrl(vehicle, TelemetryTime.WindowFrom, TelemetryTime.WindowTo)));
        own.GetProperty("items").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Invalid_batch_and_position_return_400()
    {
        var http = Client();
        var vehicle = Guid.NewGuid();

        var empty = await RecordAsync(http, vehicle);
        empty.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await empty.Content.ReadAsStringAsync()).Should().Contain("Positions");

        var tooMany = await RecordAsync(http, vehicle, Enumerable.Range(0, 1001).Select(i => Position(T(-i))).ToArray());
        tooMany.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var badLatitude = await RecordAsync(http, vehicle, Position(T(0), latitude: 91));
        badLatitude.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await badLatitude.Content.ReadAsStringAsync()).Should().Contain("LATITUDE_OUT_OF_RANGE");
    }
}

[Collection("Mongo")]
public sealed class TelemetryRestTestsMongo : TelemetryRestTestsBase
{
    public TelemetryRestTestsMongo(MongoStoreFixture fixture) : base(fixture.Factory) { }
}

[Collection("Postgres")]
public sealed class TelemetryRestTestsPostgres : TelemetryRestTestsBase
{
    public TelemetryRestTestsPostgres(PostgresStoreFixture fixture) : base(fixture.Factory) { }

    [Fact]
    public async Task Telemetry_write_succeeds_when_primary_is_Postgres()
    {
        // Review Focus 5: the primary (Postgres) cannot open a transaction; aggregate commands fail,
        // telemetry writes and reads still work because they never touch the primary's unit of work.
        using var outage = new PrimaryStoreOutageApiFactory();
        var http = outage.CreateTenantClient();

        var order = await http.PostAsJsonAsync("/odata/Orders",
            new { Id = Guid.NewGuid(), OrderDate = "2001-01-01T00:00:00Z", Data = "{}", Items = Array.Empty<object>() });
        order.IsSuccessStatusCode.Should().BeFalse("the simulated outage must be in the aggregate command path");

        var vehicle = Guid.NewGuid();
        var post = await RecordAsync(http, vehicle, Position(T(0)), Position(T(1)));
        post.StatusCode.Should().Be(HttpStatusCode.OK, await post.Content.ReadAsStringAsync());

        var latest = await http.GetFromJsonAsync<JsonElement>($"/api/vehicles/{vehicle}/positions/latest");
        latest[0].GetProperty("timestamp").GetDateTimeOffset().Should().Be(T(1));
    }
}
