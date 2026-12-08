using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using OpenFlowErp.Core.Persistence;

namespace OpenFlowErp.Infrastructure.Persistence;

/// <summary>
/// Base design-time factory used by <c>dotnet ef</c> (migrations add/script/bundle) for provider-specific
/// module contexts. It never reads application configuration or credentials; migration commands that need a
/// live database receive the connection via <c>--connection</c>.
/// </summary>
public abstract class ModuleDesignTimeDbContextFactory<TContext> : IDesignTimeDbContextFactory<TContext>
    where TContext : ModuleDbContext
{
    protected abstract DatabaseProvider Provider { get; }

    protected abstract string Schema { get; }

    public TContext CreateDbContext(string[] args)
    {
        var connectionString = Provider == DatabaseProvider.PostgreSQL
            ? "Host=localhost;Database=openerp_design_time"
            : "Data Source=openerp.design-time.db";

        var builder = new DbContextOptionsBuilder<TContext>();
        ModuleDbContextOptions.Configure(builder, Provider, connectionString, Schema);
        return CreateContext(builder.Options);
    }

    protected abstract TContext CreateContext(DbContextOptions<TContext> options);
}
