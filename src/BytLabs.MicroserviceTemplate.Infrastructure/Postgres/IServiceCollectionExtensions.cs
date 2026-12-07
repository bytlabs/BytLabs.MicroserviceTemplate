using BytLabs.DataAccess.Builder;
using BytLabs.DataAccess.EntityFramework.Builder;
using BytLabs.DataAccess.EntityFramework;
using BytLabs.DataAccess.EntityFramework.Configuration;
using BytLabs.MicroserviceTemplate.Domain.EntityDefs.Aggregates;
using BytLabs.MicroserviceTemplate.Domain.Orders.Aggregates;
using BytLabs.MicroserviceTemplate.Domain.Products.Aggregates;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace BytLabs.MicroserviceTemplate.Infrastructure.Postgres
{
    internal static class IServiceCollectionExtensions
    {
        /// <summary>
        /// PostgreSQL primary store (EF Core): per-tenant DbContext, repositories and read-side
        /// IQueryable, registered as the data source named "Primary". It keeps binding the top-level
        /// <c>EfDatabaseConfiguration</c> section. While it is the only EF source, un-keyed
        /// <c>DbContext</c> / <c>AppDbContext</c> / <c>EfDatabaseFactory&lt;AppDbContext&gt;</c> still resolve.
        /// </summary>
        internal static IDataAccessBuilder AddPostgresStore(this IDataAccessBuilder builder)
        {
            // EfRepository flushes each write via SaveChangesAsync, so inline domain-event handlers that
            // re-read the just-written aggregate work the same as on MongoDB (which writes eagerly).
            return builder.AddEntityFramework<AppDbContext>(
                    "Primary",
                    (options, connectionString) => options.UseNpgsql(
                        connectionString,
                        npgsql => npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.GetName().Name)),
                    nameof(EfDatabaseConfiguration))
                .WithRepository<Order, Guid>()
                .WithRepository<Product, Guid>()
                .WithRepository<EntityDef, Guid>();
        }
    }
}
