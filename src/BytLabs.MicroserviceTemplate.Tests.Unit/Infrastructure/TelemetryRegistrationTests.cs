using BytLabs.Application.DataAccess.TimeSeries;
using BytLabs.DataAccess.Builder;
using BytLabs.MicroserviceTemplate.Application.Telemetry;
using BytLabs.MicroserviceTemplate.Domain.Telemetry;
using BytLabs.MicroserviceTemplate.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BytLabs.MicroserviceTemplate.Tests.Unit.Infrastructure;

/// <summary>
/// Telemetry is opt-in by configuration: without a <c>DataSources:Telemetry</c> section the service still
/// starts, and the telemetry repository fails with a clear error instead of a DI exception. Registration
/// only - nothing here connects to a database.
/// </summary>
public class TelemetryRegistrationTests
{
    private static ConfigurationManager Configuration(bool withTelemetry)
    {
        var settings = new Dictionary<string, string?>
        {
            ["DataStore:Provider"] = "Mongo",
            ["MongoDatabaseConfiguration:DatabaseName"] = "unit",
            ["MongoDatabaseConfiguration:ConnectionString"] = "mongodb://localhost:27017",
            ["MongoDatabaseConfiguration:UseTransactions"] = "false",
        };
        if (withTelemetry)
        {
            settings["DataSources:Telemetry:ContactPoints:0"] = "localhost";
            settings["DataSources:Telemetry:KeyspacePrefix"] = "mstemplate";
            settings["DataSources:Telemetry:Tenants:0:TenantId"] = "Test";
        }

        var configuration = new ConfigurationManager();
        configuration.AddInMemoryCollection(settings);
        return configuration;
    }

    private static ServiceCollection Services(bool withTelemetry)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(Configuration(withTelemetry));
        return services;
    }

    [Fact]
    public async Task Without_section_resolves_unconfigured_repository_that_throws_clear_error()
    {
        using var provider = Services(withTelemetry: false).BuildServiceProvider();
        using var scope = provider.CreateScope();

        var repository = scope.ServiceProvider.GetRequiredService<ITimeSeriesRepository<VehiclePosition, VehicleSeriesKey>>();
        var act = () => repository.LatestAsync(new VehicleSeriesKey(Guid.NewGuid()), 1, null, CancellationToken.None);

        (await act.Should().ThrowAsync<TelemetryNotConfiguredException>())
            .WithMessage("Telemetry storage is not configured. Add a DataSources:Telemetry section.");

        provider.GetRequiredService<DataSourceRegistry>().Sources.Should().NotContain(s => s.Name == "Telemetry");
    }

    [Fact]
    public void With_section_registers_cassandra_source_named_Telemetry()
    {
        var services = Services(withTelemetry: true);
        var registry = (DataSourceRegistry)services.Single(d => d.ServiceType == typeof(DataSourceRegistry) && !d.IsKeyedService).ImplementationInstance!;

        registry.Sources.Should().ContainSingle(s => s.Name == "Telemetry")
            .Which.Should().Match<DataSourceDescriptor>(s => s.Provider == "Cassandra" && !s.IsTransactional);
        registry.Sources.Should().Contain(s => s.Name == "Primary");
        services.Should().Contain(d => d.ServiceType == typeof(ITimeSeriesRepository<VehiclePosition, VehicleSeriesKey>));
    }
}
