using BytLabs.MicroserviceTemplate.Client;
using BytLabs.MicroserviceTemplate.Client.Rest;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace BytLabs.MicroserviceTemplate.Tests.Accpetance.Support;

/// <summary>
/// Boots the API in-memory against a chosen store (<c>DataStore:Provider</c> = Mongo or Postgres) and
/// exposes both typed clients — the StrawberryShake GraphQL client and the Microsoft.OData.Client REST
/// client — wired to the in-memory test server. Every request carries the <c>Tenant: Test</c> header.
/// </summary>
/// <remarks>
/// Telemetry runs on a Cassandra source next to either primary store (requires the docker-compose
/// <c>bytlabs-cassandra</c> service): keyspaces <c>mstemplate_it_test</c> / <c>mstemplate_it_default</c>,
/// created at start. Pass <c>withTelemetry: false</c> to boot without any <c>DataSources:Telemetry</c>
/// section (the "Testing" environment, so appsettings.Development.json is not loaded either).
/// </remarks>
public class MatrixApiFactory : WebApplicationFactory<Program>
{
    public const string TenantId = "Test";
    public const string OtherTenantId = "default";
    public const string TelemetryKeyspacePrefix = "mstemplate_it";

    // Lets the dockerised test run reach Cassandra by service name; deliberately not a DataSources__*
    // variable, so it never creates a Telemetry section for the withTelemetry:false factories.
    private const string ContactPointVariable = "TELEMETRY_IT_CONTACT_POINT";

    private readonly string _provider;
    private readonly bool _withTelemetry;

    public MatrixApiFactory(string provider, bool withTelemetry = true)
    {
        _provider = provider;
        _withTelemetry = withTelemetry;
    }

    public string Provider => _provider;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("DataStore:Provider", _provider);

        if (_withTelemetry)
        {
            builder.UseSetting("DataSources:Telemetry:ContactPoints:0",
                Environment.GetEnvironmentVariable(ContactPointVariable) ?? "localhost");
            builder.UseSetting("DataSources:Telemetry:Port", "9042");
            builder.UseSetting("DataSources:Telemetry:LocalDatacenter", "datacenter1");
            builder.UseSetting("DataSources:Telemetry:KeyspacePrefix", TelemetryKeyspacePrefix);
            builder.UseSetting("DataSources:Telemetry:Tenants:0:TenantId", TenantId);
            builder.UseSetting("DataSources:Telemetry:Tenants:1:TenantId", OtherTenantId);
            builder.UseSetting("DataSources:Telemetry:Schema:CreateIfMissing", "true");
        }
        else
        {
            builder.UseEnvironment("Testing");
        }

        builder.ConfigureTestServices(services =>
        {
            // Authenticate every request as a fixed test user so [Authorize] resolvers are reachable.
            services.AddAuthentication(TestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
        });

        builder.ConfigureServices(services =>
        {
            services.AddSingleton<IHttpClientFactory>(_ => new CustomHttpClientFactory(() =>
            {
                var http = CreateClient(new WebApplicationFactoryClientOptions
                {
                    BaseAddress = new("http://localhost/graphql")
                });
                http.DefaultRequestHeaders.Add("Tenant", TenantId);
                return http;
            }));
            services.AddMicroserviceTemplateGraphQLClient();
        });
    }

    /// <summary>The StrawberryShake GraphQL client bound to the in-memory server.</summary>
    public IMicroserviceTemplateGraphQLClient GraphQLClient
        => Services.GetService<IMicroserviceTemplateGraphQLClient>()
           ?? throw new InvalidOperationException("Missing IMicroserviceTemplateGraphQLClient configuration.");

    /// <summary>A fresh Microsoft.OData.Client context bound to the in-memory server.</summary>
    public RestServiceContext CreateODataClient()
        => new(new Uri("http://localhost/odata/"), CreateTenantClient());

    /// <summary>A raw HttpClient carrying the tenant header (for OData bound actions / metadata).</summary>
    public HttpClient CreateTenantClient(string tenantId = TenantId)
    {
        var http = CreateClient();
        http.DefaultRequestHeaders.Add("Tenant", tenantId);
        return http;
    }
}
