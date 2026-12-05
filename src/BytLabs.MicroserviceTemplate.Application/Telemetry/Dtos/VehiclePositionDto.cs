using BytLabs.MicroserviceTemplate.Domain.Telemetry;

namespace BytLabs.MicroserviceTemplate.Application.Telemetry.Dtos
{
    /// <summary>A vehicle position as returned by the API. <see cref="Timestamp"/> is always UTC.</summary>
    public record VehiclePositionDto(Guid VehicleId, DateTimeOffset Timestamp, double Latitude, double Longitude, double? SpeedKph, double? Heading)
    {
        public static VehiclePositionDto ToDto(VehiclePosition p) =>
            new(p.VehicleId, p.Timestamp.ToUniversalTime(), p.Latitude, p.Longitude, p.SpeedKph, p.Heading);
    }
}
