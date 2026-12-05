# Telemetry time series on Cassandra (second data source)

**What it is.** Vehicle positions (`VehiclePosition`) stored as a **time series** on Cassandra or
Amazon Keyspaces, next to the switchable primary store (Mongo | Postgres) that keeps `Order`,
`Product` and `EntityDef`. It is a second, named data source (`"Telemetry"`) of the BytLabs
data-access builder, exposed through MediatR, GraphQL and plain REST.

**When to use it.** Append-mostly, high-volume readings read back **per series and time window**
(GPS positions, sensor or meter readings). Not for aggregates: there is no `IRepository`, no LINQ,
no GraphQL `where` / OData `$filter` over a time series - every read is one series and a bounded
window, paged with an opaque continuation token.

**How it works.**

- *Domain* - a point implements `ITimeSeriesPoint<TSeriesKey>`; the series key is a record. The
  constructor guards the coordinates (`DomainException`).

  ```csharp
  public sealed record VehicleSeriesKey(Guid VehicleId);
  public sealed record VehiclePosition(...) : ITimeSeriesPoint<VehicleSeriesKey>
  {
      public VehicleSeriesKey SeriesKey => new(VehicleId);
  }
  ```

- *Infrastructure* - opt-in by configuration:

  ```csharp
  if (configuration.GetSection("DataSources:Telemetry").Exists())
      data.AddCassandra("Telemetry")
          .WithTimeSeries<VehiclePosition, VehicleSeriesKey>(ts => ts
              .Table("vehicle_positions").Bucket(TimeBucket.Day).Ttl(TimeSpan.FromDays(180)));
  else   // still boots; every telemetry call fails with TelemetryNotConfiguredException (REST 503)
      services.AddScoped<ITimeSeriesRepository<VehiclePosition, VehicleSeriesKey>,
                         UnconfiguredTimeSeriesRepository<VehiclePosition, VehicleSeriesKey>>();
  ```

- *Application* - handlers depend on `ITimeSeriesRepository<VehiclePosition, VehicleSeriesKey>`.
  `RecordVehiclePositionsCommand` is a plain MediatR `IRequest`, **not** an `ICommand`: the BytLabs
  command transaction decorator opens the primary store's unit of work for every `ICommandBase`,
  and telemetry must neither need nor wait for Postgres/Mongo. (So it validates in its handler.)
  Cassandra writes are never rolled back; appends are idempotent upserts, so retries never duplicate.
- *API* - GraphQL `recordVehiclePositions`, `vehiclePositions(vehicleId, from, to, first, after,
  order)`, `latestVehiclePositions(vehicleId, count, since)`; REST
  `POST|GET /api/vehicles/{vehicleId}/positions` and `GET .../positions/latest`. Validation →
  REST 400 / GraphQL `ValidationError` (mutation) or `VALIDATION_ERROR` (query); not configured →
  REST 503 / GraphQL `TELEMETRY_NOT_CONFIGURED`.
- *Paging* - keep calling with `continuationToken` (REST) / `after` (GraphQL) **while `hasMore` is
  true**; a page can be short, even empty, and still have more.
- *Time* - timestamps are stored in UTC with millisecond precision; a `+05:30` input reads back as
  the same instant in UTC.

**Keyspace per tenant.** `{KeyspacePrefix}_{tenantId}`, lowercased and normalised; only tenants
listed in `Tenants` are accepted.

| Prefix | Tenant | Keyspace |
|---|---|---|
| `mstemplate` | `Test` | `mstemplate_test` |
| `mstemplate` | `default` | `mstemplate_default` |
| `mstemplate_it` (acceptance tests) | `Test` | `mstemplate_it_test` |

**Sample code in this template.**
- [`Domain/Telemetry/VehiclePosition.cs`](../../src/BytLabs.MicroserviceTemplate.Domain/Telemetry/VehiclePosition.cs) - point + series key
- [`Application/Telemetry`](../../src/BytLabs.MicroserviceTemplate.Application/Telemetry) - command (non-transactional), queries, DTOs, `TelemetryNotConfiguredException`
- [`Infrastructure/Cassandra`](../../src/BytLabs.MicroserviceTemplate.Infrastructure/Cassandra) - `AddTelemetryStore`, the unconfigured stand-in
- [`Api/Controllers/VehiclePositionsController.cs`](../../src/BytLabs.MicroserviceTemplate.Api/Controllers/VehiclePositionsController.cs), [`Api/Graphql/Queries/TelemetryQueries.cs`](../../src/BytLabs.MicroserviceTemplate.Api/Graphql/Queries/TelemetryQueries.cs), [`Api/Graphql/Mutations/TelemetryMutations.cs`](../../src/BytLabs.MicroserviceTemplate.Api/Graphql/Mutations/TelemetryMutations.cs), [`Api/HotChocolate/TelemetryErrorFilter.cs`](../../src/BytLabs.MicroserviceTemplate.Api/HotChocolate/TelemetryErrorFilter.cs)
- Config: the `http + telemetry` launch profile in [`launchSettings.json`](../../src/BytLabs.MicroserviceTemplate.Api/Properties/launchSettings.json) and the docker-compose API service (local Cassandra), [`appsettings.Keyspaces.json`](../../src/BytLabs.MicroserviceTemplate.Api/appsettings.Keyspaces.json) (Amazon Keyspaces sample, placeholders)
- Tests: [`Tests.Unit/Application/Telemetry`](../../src/BytLabs.MicroserviceTemplate.Tests.Unit/Application/Telemetry/TelemetryHandlerTests.cs), [`Tests.Accpetance/Tests/Rest/TelemetryRestTests.cs`](../../src/BytLabs.MicroserviceTemplate.Tests.Accpetance/Tests/Rest/TelemetryRestTests.cs), [`…/Graphql/TelemetryGraphqlTests.cs`](../../src/BytLabs.MicroserviceTemplate.Tests.Accpetance/Tests/Graphql/TelemetryGraphqlTests.cs), [`…/TelemetryNotConfiguredTests.cs`](../../src/BytLabs.MicroserviceTemplate.Tests.Accpetance/Tests/TelemetryNotConfiguredTests.cs)

**Reference (BytLabs.BackendPackages).** `BytLabs.DataAccess.Cassandra` (`AddCassandra`,
`WithTimeSeries`, keyspace per tenant, Keyspaces flavor); `BytLabs.Application`
(`ITimeSeriesRepository`, `TimeSeriesQuery`, `TimeSeriesPage`); `BytLabs.Domain` (`ITimeSeriesPoint`);
`BytLabs.DataAccess` ("Multiple data sources", composite unit of work).

**Related recipes.** [Service registration](service-registration.md), [Multitenancy](multitenancy.md), [CQRS command + handler](cqrs-command-handler.md), [Acceptance testing](acceptance-testing-xunit.md).
