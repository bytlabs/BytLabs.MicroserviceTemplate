using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BytLabs.MicroserviceTemplate.Tests.Accpetance.Support;
using FluentAssertions;
using Xunit;

namespace BytLabs.MicroserviceTemplate.Tests.Accpetance.Tests;

/// <summary>
/// Review Focus 1: the template started without a <c>DataSources:Telemetry</c> section boots, stays
/// healthy, and answers telemetry calls with a clear "not configured" error (REST 503, GraphQL
/// <c>TELEMETRY_NOT_CONFIGURED</c>) instead of a dependency-injection failure.
/// </summary>
public sealed class TelemetryNotConfiguredTests : IClassFixture<TelemetryNotConfiguredTests.Fixture>
{
    public sealed class Fixture : IDisposable
    {
        public MatrixApiFactory Factory { get; } = new("Mongo", withTelemetry: false);

        public void Dispose() => Factory.Dispose();
    }

    private const string Message = "Telemetry storage is not configured. Add a DataSources:Telemetry section.";
    private readonly MatrixApiFactory _factory;

    public TelemetryNotConfiguredTests(Fixture fixture) => _factory = fixture.Factory;

    [Fact]
    public async Task Health_is_healthy_without_a_telemetry_section()
    {
        // No Tenant header: a liveness probe does not send one. (The Mongo primary's check needs no tenant.)
        var response = await _factory.CreateClient().GetAsync("/healthz");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("Healthy");
    }

    [Fact]
    public async Task Rest_telemetry_routes_return_503()
    {
        var http = _factory.CreateTenantClient();
        var vehicle = Guid.NewGuid();

        var get = await http.GetAsync($"/api/vehicles/{vehicle}/positions?from=2026-01-01T00:00:00Z&to=2026-01-02T00:00:00Z");
        get.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await get.Content.ReadAsStringAsync()).Should().Contain(Message).And.Contain("TELEMETRY_NOT_CONFIGURED");

        var latest = await http.GetAsync($"/api/vehicles/{vehicle}/positions/latest");
        latest.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);

        var post = await http.PostAsJsonAsync($"/api/vehicles/{vehicle}/positions",
            new { positions = new[] { new { timestamp = "2026-01-01T00:00:00Z", latitude = 1.0, longitude = 2.0 } } });
        post.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task Graphql_telemetry_fields_return_TELEMETRY_NOT_CONFIGURED()
    {
        var http = _factory.CreateTenantClient();
        var vehicle = Guid.NewGuid();

        var query = await PostAsync(http, "query($v: ID!) { latestVehiclePositions(vehicleId: $v) { timestamp } }", new { v = vehicle });
        query.GetProperty("errors")[0].GetProperty("extensions").GetProperty("code").GetString().Should().Be("TELEMETRY_NOT_CONFIGURED");
        query.GetProperty("errors")[0].GetProperty("message").GetString().Should().Be(Message);

        var mutation = await PostAsync(http,
            "mutation($v: ID!) { recordVehiclePositions(input: { vehicleId: $v, positions: [{ timestamp: \"2026-01-01T00:00:00Z\", latitude: 1, longitude: 2 }] }) { recordVehiclePositionsResult { recorded } } }",
            new { v = vehicle });
        mutation.GetProperty("errors")[0].GetProperty("extensions").GetProperty("code").GetString().Should().Be("TELEMETRY_NOT_CONFIGURED");
    }

    [Fact]
    public async Task Aggregates_still_work_without_telemetry()
    {
        var http = _factory.CreateTenantClient();
        var id = Guid.NewGuid();

        var post = await http.PostAsJsonAsync("/odata/Orders",
            new { Id = id, OrderDate = "2001-01-01T00:00:00Z", Data = "{}", Items = Array.Empty<object>() });

        post.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    private static async Task<JsonElement> PostAsync(HttpClient http, string query, object variables)
    {
        var response = await http.PostAsJsonAsync("/graphql", new { query, variables });
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
    }
}
