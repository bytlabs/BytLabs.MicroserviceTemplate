using BytLabs.Application.DataAccess;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace BytLabs.MicroserviceTemplate.Tests.Accpetance.Support;

/// <summary>Timestamps for telemetry tests: recent (LatestAsync looks back 30 days), whole seconds, UTC.</summary>
public static class TelemetryTime
{
    /// <summary>One hour ago, truncated to the minute.</summary>
    public static DateTimeOffset Base { get; } = Truncate(DateTimeOffset.UtcNow).AddHours(-1);

    /// <summary>A window that holds every timestamp the tests write (they go back at most 4 days).</summary>
    public static DateTimeOffset WindowFrom => Base.AddDays(-5);

    public static DateTimeOffset WindowTo => Base.AddDays(1);

    public static string Iso(DateTimeOffset value) => value.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz");

    private static DateTimeOffset Truncate(DateTimeOffset value) =>
        new(value.Year, value.Month, value.Day, value.Hour, value.Minute, 0, TimeSpan.Zero);
}

/// <summary>
/// The Postgres-backed API with the primary store "down" for command transactions: every attempt to
/// open the unit of work fails, as it would with Postgres unreachable. Aggregate commands fail; the
/// telemetry command path must not notice (Review Focus 5).
/// </summary>
public sealed class PrimaryStoreOutageApiFactory : MatrixApiFactory
{
    public const string OutageMessage = "Primary store unavailable (simulated outage).";

    public PrimaryStoreOutageApiFactory() : base("Postgres")
    {
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services => services.AddScoped<IUnitOfWork, UnavailableUnitOfWork>());
    }

    private sealed class UnavailableUnitOfWork : IUnitOfWork
    {
        public Task OpenTransactionAsync() => throw new InvalidOperationException(OutageMessage);

        public Task CommitAsync() => throw new InvalidOperationException(OutageMessage);

        public Task RollbackAsync() => Task.CompletedTask;

        public void Dispose()
        {
        }
    }
}
