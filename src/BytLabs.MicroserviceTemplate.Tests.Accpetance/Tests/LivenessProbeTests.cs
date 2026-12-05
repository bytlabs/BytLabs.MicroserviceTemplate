using System.Net;
using BytLabs.MicroserviceTemplate.Tests.Accpetance.Support;

namespace BytLabs.MicroserviceTemplate.Tests.Accpetance.Tests;

/// <summary>
/// Kubernetes-style liveness/readiness probes call /healthz with no Tenant header. The store's
/// health must not depend on resolving a request tenant.
/// </summary>
public abstract class LivenessProbeTestsBase(MatrixApiFactory factory)
{
    [Fact]
    public async Task Healthz_without_tenant_header_is_healthy()
    {
        var response = await factory.CreateClient().GetAsync("/healthz");
        var body = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
    }
}

[Collection("Mongo")]
public sealed class LivenessProbeTestsMongo(MongoStoreFixture fixture) : LivenessProbeTestsBase(fixture.Factory);

[Collection("Postgres")]
public sealed class LivenessProbeTestsPostgres(PostgresStoreFixture fixture) : LivenessProbeTestsBase(fixture.Factory);
