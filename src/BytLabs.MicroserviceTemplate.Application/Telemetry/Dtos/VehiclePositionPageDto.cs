namespace BytLabs.MicroserviceTemplate.Application.Telemetry.Dtos
{
    /// <summary>
    /// One page of a vehicle's positions. Keep asking with <see cref="ContinuationToken"/> while
    /// <see cref="HasMore"/> is true: a page may hold fewer items than asked for - even none - and still
    /// have more to come.
    /// </summary>
    public record VehiclePositionPageDto(IReadOnlyList<VehiclePositionDto> Items, string? ContinuationToken, bool HasMore);
}
