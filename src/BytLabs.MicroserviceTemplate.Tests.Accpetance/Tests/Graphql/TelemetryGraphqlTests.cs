using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BytLabs.MicroserviceTemplate.Tests.Accpetance.Support;
using FluentAssertions;
using Xunit;

namespace BytLabs.MicroserviceTemplate.Tests.Accpetance.Graphql;

// Vehicle-position telemetry over GraphQL (recordVehiclePositions / vehiclePositions /
// latestVehiclePositions), on Cassandra next to each primary store. Raw JSON over HTTP - the
// StrawberryShake client is not regenerated for these fields.
public abstract class TelemetryGraphqlTestsBase
{
    private const string RecordMutation = """
        mutation Record($input: RecordVehiclePositionsInput!) {
          recordVehiclePositions(input: $input) {
            recordVehiclePositionsResult { recorded }
            errors {
              __typename
              ... on ValidationError { message fields { field message } }
              ... on BusinessError { message code }
            }
          }
        }
        """;

    private const string RangeQuery = """
        query Range($vehicleId: ID!, $from: DateTime!, $to: DateTime!, $first: Int, $after: String) {
          vehiclePositions(vehicleId: $vehicleId, from: $from, to: $to, first: $first, after: $after) {
            items { vehicleId timestamp latitude longitude speedKph heading }
            continuationToken
            hasMore
          }
        }
        """;

    private const string LatestQuery = """
        query Latest($vehicleId: ID!, $count: Int) {
          latestVehiclePositions(vehicleId: $vehicleId, count: $count) { timestamp latitude }
        }
        """;

    private readonly MatrixApiFactory _factory;
    protected TelemetryGraphqlTestsBase(MatrixApiFactory factory) => _factory = factory;

    protected static DateTimeOffset T(double minutes) => TelemetryTime.Base.AddMinutes(minutes);

    protected static object Position(DateTimeOffset at, double latitude = 51.5) =>
        new { timestamp = TelemetryTime.Iso(at), latitude, longitude = -0.12, speedKph = 42.5, heading = 90.0 };

    /// <summary>Posts a GraphQL request and returns the whole response document (data + errors).</summary>
    protected static async Task<JsonElement> GraphqlAsync(HttpClient http, string query, object variables)
    {
        var response = await http.PostAsJsonAsync("/graphql", new { query, variables });
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().BeOneOf([HttpStatusCode.OK, HttpStatusCode.BadRequest, HttpStatusCode.InternalServerError], body);
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    protected static async Task<JsonElement> RecordAsync(HttpClient http, Guid vehicleId, params object[] positions)
    {
        var doc = await GraphqlAsync(http, RecordMutation, new { input = new { vehicleId, positions } });
        return doc.GetProperty("data").GetProperty("recordVehiclePositions");
    }

    private static async Task<JsonElement> RangeAsync(HttpClient http, Guid vehicleId, int? first = null, string? after = null,
        DateTimeOffset? from = null, DateTimeOffset? to = null)
    {
        // Omit (rather than null) the optional variables, so the arguments' defaults apply.
        var variables = new Dictionary<string, object>
        {
            ["vehicleId"] = vehicleId,
            ["from"] = TelemetryTime.Iso(from ?? TelemetryTime.WindowFrom),
            ["to"] = TelemetryTime.Iso(to ?? TelemetryTime.WindowTo),
        };
        if (first != null) variables["first"] = first;
        if (after != null) variables["after"] = after;
        return await GraphqlAsync(http, RangeQuery, variables);
    }

    private static JsonElement Page(JsonElement doc)
    {
        doc.TryGetProperty("errors", out var errors).Should().BeFalse(errors.ToString());
        return doc.GetProperty("data").GetProperty("vehiclePositions");
    }

    private static List<DateTimeOffset> Timestamps(JsonElement items) =>
        items.EnumerateArray().Select(i => i.GetProperty("timestamp").GetDateTimeOffset()).ToList();

    private static void ShouldBeValidationError(JsonElement doc, string field)
    {
        var error = doc.GetProperty("errors")[0];
        error.GetProperty("extensions").GetProperty("code").GetString().Should().Be("VALIDATION_ERROR");
        error.GetProperty("extensions").GetProperty("fields").EnumerateArray()
            .Select(f => f.GetProperty("field").GetString()).Should().Contain(field);
    }

    private HttpClient Client(string tenant = MatrixApiFactory.TenantId) => _factory.CreateTenantClient(tenant);

    [Fact]
    public async Task Record_then_query_range_returns_points_newest_first()
    {
        var http = Client();
        var vehicle = Guid.NewGuid();
        var result = await RecordAsync(http, vehicle, Position(T(0)), Position(T(2)), Position(T(1)));
        result.GetProperty("errors").ValueKind.Should().Be(JsonValueKind.Null);
        result.GetProperty("recordVehiclePositionsResult").GetProperty("recorded").GetInt32().Should().Be(3);

        var page = Page(await RangeAsync(http, vehicle));

        Timestamps(page.GetProperty("items")).Should().Equal(T(2), T(1), T(0));
        page.GetProperty("items")[0].GetProperty("vehicleId").GetString().Should().Be(vehicle.ToString());
        page.GetProperty("items")[0].GetProperty("heading").GetDouble().Should().Be(90);
        page.GetProperty("hasMore").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Re_recording_same_positions_does_not_duplicate()
    {
        var http = Client();
        var vehicle = Guid.NewGuid();
        object[] batch = [Position(T(0)), Position(T(1)), Position(T(2))];

        await RecordAsync(http, vehicle, batch);
        await RecordAsync(http, vehicle, batch);

        Page(await RangeAsync(http, vehicle)).GetProperty("items").GetArrayLength().Should().Be(3);
    }

    [Fact]
    public async Task Paging_with_continuationToken_returns_all_points_once()
    {
        var http = Client();
        var vehicle = Guid.NewGuid();
        var expected = Enumerable.Range(0, 12).Select(i => T(-i * 6 * 60)).ToList();
        await RecordAsync(http, vehicle, expected.Select(t => Position(t)).ToArray());

        var seen = new List<DateTimeOffset>();
        string? after = null;
        var pages = 0;
        do
        {
            var page = Page(await RangeAsync(http, vehicle, first: 5, after: after));
            seen.AddRange(Timestamps(page.GetProperty("items")));
            after = page.GetProperty("continuationToken").GetString();
            page.GetProperty("hasMore").GetBoolean().Should().Be(after != null);
        }
        while (after != null && ++pages < 50);

        seen.Should().Equal(expected.OrderByDescending(t => t));
    }

    [Fact]
    public async Task Latest_returns_most_recent_position()
    {
        var http = Client();
        var vehicle = Guid.NewGuid();
        await RecordAsync(http, vehicle, Position(T(-30), 10), Position(T(0), 30), Position(T(-10), 20));

        var doc = await GraphqlAsync(http, LatestQuery, new { vehicleId = vehicle });
        var latest = doc.GetProperty("data").GetProperty("latestVehiclePositions");
        latest.GetArrayLength().Should().Be(1);
        latest[0].GetProperty("timestamp").GetDateTimeOffset().Should().Be(T(0));
        latest[0].GetProperty("latitude").GetDouble().Should().Be(30);
    }

    [Fact]
    public async Task Unknown_vehicle_returns_empty_page_with_null_token()
    {
        var page = Page(await RangeAsync(Client(), Guid.NewGuid()));

        page.GetProperty("items").GetArrayLength().Should().Be(0);
        page.GetProperty("continuationToken").ValueKind.Should().Be(JsonValueKind.Null);
        page.GetProperty("hasMore").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Reversed_range_returns_400_or_ValidationError()
    {
        var doc = await RangeAsync(Client(), Guid.NewGuid(), from: TelemetryTime.WindowTo, to: TelemetryTime.WindowFrom);
        ShouldBeValidationError(doc, "From");
    }

    [Fact]
    public async Task Page_size_over_5000_returns_400_or_ValidationError()
    {
        var doc = await RangeAsync(Client(), Guid.NewGuid(), first: 5001);
        ShouldBeValidationError(doc, "PageSize");
    }

    [Fact]
    public async Task Non_utc_timestamps_read_back_as_same_instant_in_utc()
    {
        var http = Client();
        var vehicle = Guid.NewGuid();
        var instant = T(0);
        await RecordAsync(http, vehicle, Position(instant.ToOffset(TimeSpan.FromHours(5.5))));

        var page = Page(await RangeAsync(http, vehicle));
        var raw = page.GetProperty("items")[0].GetProperty("timestamp").GetString()!;
        var read = DateTimeOffset.Parse(raw);
        read.Should().Be(instant);
        read.Offset.Should().Be(TimeSpan.Zero, raw);
    }

    [Fact]
    public async Task Tenant_default_cannot_see_tenant_Test_positions()
    {
        var vehicle = Guid.NewGuid();
        await RecordAsync(Client(), vehicle, Position(T(0)));

        Page(await RangeAsync(Client(MatrixApiFactory.OtherTenantId), vehicle)).GetProperty("items").GetArrayLength().Should().Be(0);
        Page(await RangeAsync(Client(), vehicle)).GetProperty("items").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Invalid_batch_and_position_return_payload_errors()
    {
        var http = Client();
        var vehicle = Guid.NewGuid();

        var empty = await RecordAsync(http, vehicle);
        empty.GetProperty("recordVehiclePositionsResult").ValueKind.Should().Be(JsonValueKind.Null);
        empty.GetProperty("errors")[0].GetProperty("__typename").GetString().Should().Be("ValidationError");

        var badLatitude = await RecordAsync(http, vehicle, Position(T(0), latitude: 91));
        var error = badLatitude.GetProperty("errors")[0];
        error.GetProperty("__typename").GetString().Should().Be("BusinessError");
        error.GetProperty("code").GetString().Should().Be("LATITUDE_OUT_OF_RANGE");
    }
}

[Collection("Mongo")]
public sealed class TelemetryGraphqlTestsMongo : TelemetryGraphqlTestsBase
{
    public TelemetryGraphqlTestsMongo(MongoStoreFixture fixture) : base(fixture.Factory) { }
}

[Collection("Postgres")]
public sealed class TelemetryGraphqlTestsPostgres : TelemetryGraphqlTestsBase
{
    public TelemetryGraphqlTestsPostgres(PostgresStoreFixture fixture) : base(fixture.Factory) { }

    [Fact]
    public async Task Telemetry_write_succeeds_when_primary_is_Postgres()
    {
        // Review Focus 5: see TelemetryRestTestsPostgres - the primary cannot open a transaction.
        using var outage = new PrimaryStoreOutageApiFactory();
        var http = outage.CreateTenantClient();

        var order = await GraphqlAsync(http,
            "mutation { createOrder(input: { orderId: \"" + Guid.NewGuid() + "\", orderDate: \"2001-01-01T00:00:00Z\", items: [] }) { errors { __typename } } }",
            new { });
        order.TryGetProperty("errors", out _).Should().BeTrue("the simulated outage must be in the aggregate command path");

        var vehicle = Guid.NewGuid();
        var result = await RecordAsync(http, vehicle, Position(T(0)));
        result.GetProperty("errors").ValueKind.Should().Be(JsonValueKind.Null);
        result.GetProperty("recordVehiclePositionsResult").GetProperty("recorded").GetInt32().Should().Be(1);
    }
}
