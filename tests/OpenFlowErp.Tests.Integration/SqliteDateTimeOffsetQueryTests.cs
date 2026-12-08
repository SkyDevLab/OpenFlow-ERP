using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Identity.Domain;
using OpenFlowErp.Modules.Identity.Persistence;

namespace OpenFlowErp.Tests.Integration;

/// <summary>
/// SQLite cannot natively compare or order DateTimeOffset values. Module persistence stores them as UTC ticks so
/// these queries translate to SQL and use instant semantics regardless of the original offset.
/// </summary>
public sealed class SqliteDateTimeOffsetQueryTests : IAsyncLifetime
{
    private static readonly DateTimeOffset BaseUtc = new(2026, 2, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly FixedTimeProvider _clock = new();

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        await using var context = CreateContext();
        await context.Database.MigrateAsync();

        // Instants expressed with different offsets; insertion order deliberately differs from time order.
        await AddAsync(context, "c@example.com", BaseUtc.AddHours(2).ToOffset(TimeSpan.FromHours(-8)));
        await AddAsync(context, "a@example.com", BaseUtc.AddHours(-1).ToOffset(TimeSpan.FromHours(9)));
        await AddAsync(context, "b@example.com", BaseUtc.ToOffset(TimeSpan.FromHours(5.5)));
    }

    public async Task DisposeAsync() => await _connection.DisposeAsync();

    [Fact]
    public async Task OrderBy_DateTimeOffset_TranslatesAndOrdersByInstant()
    {
        await using var context = CreateContext();

        var query = context.Users.OrderBy(u => u.CreatedAtUtc).Select(u => u.Email);
        var emails = await query.ToListAsync();

        Assert.Contains("ORDER BY", query.ToQueryString());
        Assert.Equal(["a@example.com", "b@example.com", "c@example.com"], emails);
    }

    [Fact]
    public async Task OrderByDescending_DateTimeOffset_TranslatesAndOrdersByInstant()
    {
        await using var context = CreateContext();

        var emails = await context.Users.OrderByDescending(u => u.CreatedAtUtc).Select(u => u.Email).ToListAsync();

        Assert.Equal(["c@example.com", "b@example.com", "a@example.com"], emails);
    }

    [Fact]
    public async Task Comparison_WithParameterInDifferentOffset_UsesInstantSemantics()
    {
        await using var context = CreateContext();
        var threshold = BaseUtc.ToOffset(TimeSpan.FromHours(-3));

        var query = context.Users
            .Where(u => u.CreatedAtUtc >= threshold)
            .OrderBy(u => u.CreatedAtUtc)
            .Select(u => u.Email);
        var after = await query.ToListAsync();
        var before = await context.Users.CountAsync(u => u.CreatedAtUtc < threshold);
        var exact = await context.Users.SingleAsync(u => u.CreatedAtUtc == threshold);

        Assert.Contains("WHERE", query.ToQueryString());
        Assert.Equal(["b@example.com", "c@example.com"], after);
        Assert.Equal(1, before);
        Assert.Equal("b@example.com", exact.Email);
    }

    [Fact]
    public async Task NullableDateTimeOffset_ComparisonAndAggregation_Translate()
    {
        await using (var context = CreateContext())
        {
            var user = await context.Users.SingleAsync(u => u.Email == "a@example.com");
            _clock.UtcNow = BaseUtc.AddDays(1);
            context.Entry(user).Property(u => u.DisplayName).CurrentValue = "Updated";
            await context.SaveChangesAsync();
        }

        await using var verify = CreateContext();
        var updated = await verify.Users.Where(u => u.UpdatedAtUtc > BaseUtc).Select(u => u.Email).ToListAsync();
        var latest = await verify.Users.MaxAsync(u => u.CreatedAtUtc);

        Assert.Equal(["a@example.com"], updated);
        Assert.Equal(BaseUtc.AddHours(2), latest);
        Assert.Equal(TimeSpan.Zero, latest.Offset);
    }

    private SqliteIdentityDbContext CreateContext()
    {
        var builder = new DbContextOptionsBuilder<SqliteIdentityDbContext>();
        ModuleDbContextOptions.Configure(builder, DatabaseProvider.Sqlite, "Data Source=:memory:", IdentityDbContext.SchemaName);
        builder.UseSqlite(_connection);
        builder.AddInterceptors(new AuditTimestampsInterceptor(_clock));
        return new SqliteIdentityDbContext(builder.Options);
    }

    private async Task AddAsync(IdentityDbContext context, string email, DateTimeOffset createdAt)
    {
        _clock.UtcNow = createdAt;
        context.Users.Add(new UserAccount(email, email));
        await context.SaveChangesAsync();
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = BaseUtc;

        public override DateTimeOffset GetUtcNow() => UtcNow;
    }
}
