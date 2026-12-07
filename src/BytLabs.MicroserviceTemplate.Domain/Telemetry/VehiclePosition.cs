using BytLabs.Domain.Exceptions;
using BytLabs.Domain.TimeSeries;

namespace BytLabs.MicroserviceTemplate.Domain.Telemetry
{
    /// <summary>Identifies one vehicle's position series.</summary>
    public sealed record VehicleSeriesKey(Guid VehicleId);

    /// <summary>
    /// One GPS reading of a vehicle: a time-series point, stored on the Telemetry (Cassandra) source.
    /// Not an aggregate - there is no repository, no audit info and no domain events; points are
    /// appended and read back per vehicle and time window.
    /// </summary>
    public sealed record VehiclePosition : ITimeSeriesPoint<VehicleSeriesKey>
    {
        /// <exception cref="DomainException">
        /// The vehicle id is empty, the latitude is outside -90..90 or the longitude outside -180..180.
        /// </exception>
        public VehiclePosition(Guid VehicleId, DateTimeOffset Timestamp, double Latitude, double Longitude, double? SpeedKph, double? Heading)
        {
            if (VehicleId == Guid.Empty)
                throw new DomainException("A vehicle position needs a vehicle id.", "VEHICLE_ID_REQUIRED", nameof(VehicleId));
            if (double.IsNaN(Latitude) || Latitude < -90 || Latitude > 90)
                throw new DomainException($"Latitude {Latitude} is outside -90..90.", "LATITUDE_OUT_OF_RANGE", nameof(Latitude));
            if (double.IsNaN(Longitude) || Longitude < -180 || Longitude > 180)
                throw new DomainException($"Longitude {Longitude} is outside -180..180.", "LONGITUDE_OUT_OF_RANGE", nameof(Longitude));

            this.VehicleId = VehicleId;
            this.Timestamp = Timestamp;
            this.Latitude = Latitude;
            this.Longitude = Longitude;
            this.SpeedKph = SpeedKph;
            this.Heading = Heading;
        }

        public Guid VehicleId { get; }

        /// <summary>When the reading was taken. Stored and read back in UTC (millisecond precision).</summary>
        public DateTimeOffset Timestamp { get; }

        public double Latitude { get; }

        public double Longitude { get; }

        public double? SpeedKph { get; }

        public double? Heading { get; }

        public VehicleSeriesKey SeriesKey => new(VehicleId);
    }
}
