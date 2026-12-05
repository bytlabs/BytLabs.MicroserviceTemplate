using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using BytLabs.Application;
using BytLabs.DataAccess;
using BytLabs.MicroserviceTemplate.Infrastructure.Cassandra;
using BytLabs.MicroserviceTemplate.Infrastructure.MongoDb;
using BytLabs.MicroserviceTemplate.Infrastructure.Postgres;
using BytLabs.MicroserviceTemplate.Application.Orders.Commands.CreateOrder;
using BytLabs.MicroserviceTemplate.Application.Common.Services;
using BytLabs.MicroserviceTemplate.Application.Products.Mapping;
using BytLabs.MicroserviceTemplate.Application.Orders.Mapping;
using BytLabs.MicroserviceTemplate.Application.EntityDefs.Mapping;
using BytLabs.MicroserviceTemplate.Infrastructure.Common.Services;

namespace BytLabs.MicroserviceTemplate.Infrastructure;

public static class ServiceExtensions
{
    /// <summary>
    /// Adds infrastructure services. The persistence store is selected by
    /// <c>DataStore:Provider</c> in configuration ("Mongo" [default] or "Postgres").
    /// Both transports (GraphQL + REST) run on whichever store is wired. Vehicle-position telemetry is
    /// a second, Cassandra source, added only when a <c>DataSources:Telemetry</c> section exists.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, ConfigurationManager configuration)
    {
        if (services == null) throw new ArgumentNullException(nameof(services));
        if (configuration == null) throw new ArgumentNullException(nameof(configuration));

        services.AddCQS([typeof(CreateOrderCommand).Assembly]);
        services.AddAutoMapper(
            typeof(OrderMappingProfile),
            typeof(ProductMappingProfile),
            typeof(EntityDefMappingProfile));
        services.AddSingleton<IEmailService, MyCustomEmailService>();

        var store = configuration.GetSection("DataStore").Get<DataStoreConfiguration>() ?? new DataStoreConfiguration();
        var data = services.AddDataAccess(configuration);
        if (string.Equals(store.Provider, "Postgres", StringComparison.OrdinalIgnoreCase))
            data.AddPostgresStore();
        else
            data.AddMongoStore();

        // Vehicle positions on Cassandra, only when DataSources:Telemetry is configured.
        data.AddTelemetryStore(configuration);

        return services;
    }
   
}
