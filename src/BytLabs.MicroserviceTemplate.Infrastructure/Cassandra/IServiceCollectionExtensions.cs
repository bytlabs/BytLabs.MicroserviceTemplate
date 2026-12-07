using BytLabs.Application.DataAccess.TimeSeries;
using BytLabs.DataAccess.Builder;
using BytLabs.DataAccess.Cassandra;
using BytLabs.DataAccess.Cassandra.TimeSeries;
using BytLabs.MicroserviceTemplate.Domain.Telemetry;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BytLabs.MicroserviceTemplate.Infrastructure.Cassandra
{
    internal static class IServiceCollectionExtensions
    {
        internal const string TelemetrySourceName = "Telemetry";
        internal const string TelemetrySection = "DataSources:" + TelemetrySourceName;

        /// <summary>
        /// Telemetry store: vehicle positions on Cassandra / Amazon Keyspaces (keyspace per tenant), as the
        /// data source named "Telemetry". Opt-in: only when a <c>DataSources:Telemetry</c> section exists;
        /// otherwise the repository is a stand-in that throws <c>TelemetryNotConfiguredException</c>, so
        /// the template still runs without Cassandra.
        /// </summary>
        internal static IDataAccessBuilder AddTelemetryStore(this IDataAccessBuilder builder, IConfiguration configuration)
        {
            if (!configuration.GetSection(TelemetrySection).Exists())
            {
                builder.Services.AddScoped<ITimeSeriesRepository<VehiclePosition, VehicleSeriesKey>,
                    UnconfiguredTimeSeriesRepository<VehiclePosition, VehicleSeriesKey>>();
                return builder;
            }

            return builder.AddCassandra(TelemetrySourceName)
                .WithTimeSeries<VehiclePosition, VehicleSeriesKey>(ts => ts
                    .Table("vehicle_positions")
                    .Bucket(TimeBucket.Day)
                    .Ttl(TimeSpan.FromDays(180)));
        }
    }
}
