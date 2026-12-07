namespace BytLabs.MicroserviceTemplate.Application.Telemetry
{
    /// <summary>
    /// Thrown by every telemetry operation when the service runs without a <c>DataSources:Telemetry</c>
    /// section. The API maps it to HTTP 503 (REST) and the GraphQL error code <see cref="Code"/>.
    /// </summary>
    public sealed class TelemetryNotConfiguredException : Exception
    {
        public const string Code = "TELEMETRY_NOT_CONFIGURED";

        public TelemetryNotConfiguredException()
            : base("Telemetry storage is not configured. Add a DataSources:Telemetry section.")
        {
        }
    }
}
