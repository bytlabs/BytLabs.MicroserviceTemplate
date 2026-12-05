using BytLabs.Application.DataAccess.TimeSeries;
using BytLabs.Domain.TimeSeries;
using BytLabs.MicroserviceTemplate.Application.Telemetry;

namespace BytLabs.MicroserviceTemplate.Infrastructure.Cassandra
{
    /// <summary>
    /// Stands in for a time-series repository when no telemetry source is configured, so the service
    /// still starts and every telemetry call fails with <see cref="TelemetryNotConfiguredException"/>
    /// instead of a dependency-injection error.
    /// </summary>
    internal sealed class UnconfiguredTimeSeriesRepository<TPoint, TSeriesKey> : ITimeSeriesRepository<TPoint, TSeriesKey>
        where TPoint : ITimeSeriesPoint<TSeriesKey>
    {
        public Task AppendAsync(TPoint point, CancellationToken ct) => throw new TelemetryNotConfiguredException();

        public Task AppendBatchAsync(IReadOnlyCollection<TPoint> points, CancellationToken ct) => throw new TelemetryNotConfiguredException();

        public Task<TimeSeriesPage<TPoint>> QueryRangeAsync(TSeriesKey key, TimeSeriesQuery query, CancellationToken ct) =>
            throw new TelemetryNotConfiguredException();

        public Task<IReadOnlyList<TPoint>> LatestAsync(TSeriesKey key, int count, DateTimeOffset? since, CancellationToken ct) =>
            throw new TelemetryNotConfiguredException();
    }
}
