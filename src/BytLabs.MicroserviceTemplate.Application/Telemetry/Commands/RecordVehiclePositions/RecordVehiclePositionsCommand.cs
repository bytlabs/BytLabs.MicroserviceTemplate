using MediatR;

namespace BytLabs.MicroserviceTemplate.Application.Telemetry.Commands.RecordVehiclePositions
{
    /// <remarks>
    /// Timestamp, latitude and longitude are <see cref="System.Text.Json.Serialization.JsonRequiredAttribute">required</see>
    /// in JSON: missing, they would otherwise bind to 0001-01-01 / 0.0, which are valid-looking values.
    /// </remarks>
    public record PositionInput(
        [property: System.Text.Json.Serialization.JsonRequired] DateTimeOffset Timestamp,
        [property: System.Text.Json.Serialization.JsonRequired] double Latitude,
        [property: System.Text.Json.Serialization.JsonRequired] double Longitude,
        double? SpeedKph = null,
        double? Heading = null);

    /// <summary>Appends a batch of positions to one vehicle's series (idempotent: re-sending a point overwrites it).</summary>
    /// <remarks>
    /// Deliberately a plain MediatR <see cref="IRequest{TResponse}"/>, <b>not</b> an
    /// <c>ICommand</c>/<c>ICommandBase</c>: BytLabs' <c>CommandTransactionDecorator</c> opens the unit of
    /// work for every <c>ICommandBase</c>, and with a single transactional primary source that unit of work
    /// is the primary store's own (a Postgres transaction, or a Mongo session). Telemetry writes go to
    /// Cassandra only, so they must neither need nor wait for the primary store - a Postgres outage must not
    /// block them. The flip side is that the command validation decorator does not run either, so the
    /// handler runs <see cref="RecordVehiclePositionsCommandValidator"/> itself.
    /// </remarks>
    public record RecordVehiclePositionsCommand(Guid VehicleId, IReadOnlyList<PositionInput> Positions) : IRequest<RecordVehiclePositionsResult>;

    public record RecordVehiclePositionsResult(int Recorded);
}
