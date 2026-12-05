using BytLabs.Application.DataAccess.TimeSeries;
using BytLabs.MicroserviceTemplate.Application.Telemetry.Dtos;
using BytLabs.MicroserviceTemplate.Application.Telemetry.Queries;
using HotChocolate;
using HotChocolate.Authorization;
using HotChocolate.Types;
using BytLabs.MicroserviceTemplate.Api.Graphql.Queries.Ef;
using BytLabs.MicroserviceTemplate.Api.Graphql.Queries.Mongo;
using MediatR;

namespace BytLabs.MicroserviceTemplate.Api.Graphql.Queries;

/// <summary>
/// Telemetry fields on the query root, the same on both primary stores (EfQuery / MongoQuery):
/// vehicle positions live on the Telemetry (Cassandra) source whichever store holds the aggregates.
/// Not <c>[UsePaging]</c>/<c>[UseFiltering]</c>: a time series is read per vehicle and bounded window,
/// paged with an opaque continuation token (<c>after</c>), never filtered.
/// </summary>
/// <remarks>
/// The root type differs per store (<see cref="EfQuery"/> or <see cref="MongoQuery"/>), so each gets a
/// one-line extension below; <c>AddStoreQueryType</c> registers the one matching the configured store.
/// </remarks>
public abstract class TelemetryQueries
{
    /// <summary>One page of a vehicle's positions in [from, to). Keep paging while hasMore is true.</summary>
    [Authorize]
    public Task<VehiclePositionPageDto> GetVehiclePositions(
        Guid vehicleId,
        DateTimeOffset from,
        DateTimeOffset to,
        [Service] IMediator mediator,
        CancellationToken cancellationToken,
        int first = 500,
        string? after = null,
        TimeSeriesOrder order = TimeSeriesOrder.NewestFirst)
        => mediator.Send(new GetVehiclePositionsQuery(vehicleId, from, to, first, after, order), cancellationToken);

    /// <summary>Up to <c>count</c> newest positions of a vehicle, newest first.</summary>
    [Authorize]
    public Task<IReadOnlyList<VehiclePositionDto>> GetLatestVehiclePositions(
        Guid vehicleId,
        [Service] IMediator mediator,
        CancellationToken cancellationToken,
        int count = 1,
        DateTimeOffset? since = null)
        => mediator.Send(new GetLatestVehiclePositionsQuery(vehicleId, count, since), cancellationToken);
}

[ExtendObjectType<EfQuery>]
public sealed class EfTelemetryQueries : TelemetryQueries;

[ExtendObjectType<MongoQuery>]
public sealed class MongoTelemetryQueries : TelemetryQueries;
