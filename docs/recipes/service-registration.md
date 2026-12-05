# Service registration

**What it is.** A single `AddInfrastructure(...)` extension that composes all dependency injection:
CQS/MediatR, AutoMapper, the data sources and their repositories, class maps, and custom services.

**When to use it.** As the one wiring entry point called from `Program.cs`; add new aggregates and
services here.

**How it works.** `AddCQS(assembly)` registers commands/handlers/event-handlers; `AddAutoMapper`
registers profiles; `AddDataAccess(configuration)` starts the data-access builder, to which each
store is added as a **named data source** with its repositories. The primary store is chosen by
`DataStore:Provider` (Mongo | Postgres) and named `"Primary"`; it keeps binding the top-level
`MongoDatabaseConfiguration` / `EfDatabaseConfiguration` section. Telemetry is a second, Cassandra
source added only when `DataSources:Telemetry` exists (see [telemetry time series](telemetry-time-series.md)).

```csharp
services.AddCQS(new[] { typeof(CreateOrderCommand).Assembly });
services.AddAutoMapper(typeof(OrderMappingProfile), typeof(ProductMappingProfile));

var data = services.AddDataAccess(configuration);
if (postgres)
    data.AddEntityFramework<AppDbContext>("Primary", (o, conn) => o.UseNpgsql(conn), "EfDatabaseConfiguration")
        .WithRepository<Order, Guid>()
        .WithRepository<Product, Guid>();
else
    data.AddMongo("Primary", "MongoDatabaseConfiguration")   // installs the camelCase conventions…
        /* …so register BSON class maps here, before WithRepository auto-maps */
        .WithRepository<Order, Guid>()
        .WithRepository<Product, Guid>();
data.AddTelemetryStore(configuration);                       // Cassandra, opt-in
```

With one source per provider, un-keyed `DbContext` / `AppDbContext` / `EfDatabaseFactory<AppDbContext>`
/ `IMongoDatabase` still resolve, so code that injects them is unchanged.

**Sample code in this template.**
- [`Infrastructure/ServiceExtensions.cs`](../../src/BytLabs.MicroserviceTemplate.Infrastructure/ServiceExtensions.cs)
- [`Infrastructure/MongoDb/IServiceCollectionExtensions.cs`](../../src/BytLabs.MicroserviceTemplate.Infrastructure/MongoDb/IServiceCollectionExtensions.cs) · [`Postgres/…`](../../src/BytLabs.MicroserviceTemplate.Infrastructure/Postgres/IServiceCollectionExtensions.cs) · [`Cassandra/…`](../../src/BytLabs.MicroserviceTemplate.Infrastructure/Cassandra/IServiceCollectionExtensions.cs)

**Reference (BytLabs.BackendPackages).** `BytLabs.Application.AddCQS`; `BytLabs.DataAccess` (`AddDataAccess`, "Multiple data sources"); `BytLabs.DataAccess.MongoDB` (`AddMongo`), `BytLabs.DataAccess.EntityFramework` (`AddEntityFramework`), `BytLabs.DataAccess.Cassandra` (`AddCassandra`).

**Related recipes.** [Telemetry time series](telemetry-time-series.md), [BSON class maps](bson-class-maps.md), [Custom BSON serializer](custom-bson-serializer.md), [AutoMapper profiles](automapper-profiles.md).
