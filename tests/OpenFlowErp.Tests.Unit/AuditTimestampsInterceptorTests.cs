using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Identity.Domain;
using OpenFlowErp.Modules.Identity.Persistence;

namespace OpenFlowErp.Tests.Unit;

/// <summary>
/// Exercises the interceptor through EF Core against an in-memory SQLite connection.
/// </summary>
public sealed class AuditTimestampsInterceptorTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 8, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly TestTimeProvider _clock = new(T0);

    public AuditTimestampsInterceptorTests()
    {
        _connection.Open();
        using var context = CreateContext();
        context.Database.Migrate();
    }

    public void Dispose() => _connection.Dispose();

    private SqliteIdentityDbContext CreateContext()
    {
        var builder = new DbContextOptionsBuilder<SqliteIdentityDbContext>();
        ModuleDbContextOptions.Configure(builder, DatabaseProvider.Sqlite, "Data Source=:memory:", IdentityDbContext.SchemaName);
        builder.UseSqlite(_connection);
        builder.AddInterceptors(new AuditTimestampsInterceptor(_clock));
        return new SqliteIdentityDbContext(builder.Options);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Insert_SetsCreatedAtUtcAndLeavesUpdatedAtUtcEmpty(bool async)
    {
        var id = await InsertUserAsync(async);

        using var context = CreateContext();
        var user = await context.Users.AsNoTracking().SingleAsync(u => u.Id == id);

        Assert.Equal(T0, user.CreatedAtUtc);
        Assert.Equal(TimeSpan.Zero, user.CreatedAtUtc.Offset);
        Assert.Null(user.UpdatedAtUtc);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Update_SetsUpdatedAtUtcAndPreservesCreatedAtUtc(bool async)
    {
        var id = await InsertUserAsync(async);
        var t1 = T0.AddHours(3);
        _clock.UtcNow = t1;

        using (var context = CreateContext())
        {
            var user = await context.Users.SingleAsync(u => u.Id == id);
            context.Entry(user).Property(u => u.DisplayName).CurrentValue = "Renamed";
            context.Entry(user).Property(u => u.CreatedAtUtc).CurrentValue = t1.AddYears(-10);
            await SaveAsync(context, async);

            Assert.Equal(T0, user.CreatedAtUtc);
        }

        using var verify = CreateContext();
        var saved = await verify.Users.AsNoTracking().SingleAsync(u => u.Id == id);

        Assert.Equal("Renamed", saved.DisplayName);
        Assert.Equal(T0, saved.CreatedAtUtc);
        Assert.Equal(t1, saved.UpdatedAtUtc);
        Assert.Equal(TimeSpan.Zero, saved.UpdatedAtUtc!.Value.Offset);
    }

    [Fact]
    public async Task Update_OfDetachedEntityCannotOverwriteCreatedAtUtc()
    {
        var id = await InsertUserAsync(async: true);
        _clock.UtcNow = T0.AddDays(1);

        UserAccount detached;
        using (var context = CreateContext())
        {
            detached = await context.Users.AsNoTracking().SingleAsync(u => u.Id == id);
        }

        using (var context = CreateContext())
        {
            context.Update(detached);
            context.Entry(detached).Property(u => u.CreatedAtUtc).CurrentValue = T0.AddYears(5);
            await context.SaveChangesAsync();
        }

        using var verify = CreateContext();
        var saved = await verify.Users.AsNoTracking().SingleAsync(u => u.Id == id);
        Assert.Equal(T0, saved.CreatedAtUtc);
        Assert.Equal(T0.AddDays(1), saved.UpdatedAtUtc);
    }

    [Fact]
    public async Task Insert_NormalizesExplicitCreatedAtUtcToUtc()
    {
        var local = new DateTimeOffset(2025, 6, 1, 12, 0, 0, TimeSpan.FromHours(5.5));

        using (var context = CreateContext())
        {
            var user = new UserAccount("offset@example.com", "Offset");
            context.Users.Add(user);
            context.Entry(user).Property(u => u.CreatedAtUtc).CurrentValue = local;
            await context.SaveChangesAsync();
        }

        using var verify = CreateContext();
        var saved = await verify.Users.AsNoTracking().SingleAsync(u => u.Email == "offset@example.com");
        Assert.Equal(local.UtcDateTime, saved.CreatedAtUtc.UtcDateTime);
        Assert.Equal(TimeSpan.Zero, saved.CreatedAtUtc.Offset);
    }

    private async Task<Guid> InsertUserAsync(bool async)
    {
        using var context = CreateContext();
        var user = new UserAccount($"{Guid.NewGuid():N}@example.com", "Audit");
        context.Users.Add(user);
        await SaveAsync(context, async);
        return user.Id;
    }

    private static async Task SaveAsync(DbContext context, bool async)
    {
        if (async)
        {
            await context.SaveChangesAsync();
        }
        else
        {
            context.SaveChanges();
        }
    }
}
