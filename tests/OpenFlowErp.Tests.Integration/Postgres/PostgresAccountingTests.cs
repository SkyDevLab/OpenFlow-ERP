using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Accounting;
using OpenFlowErp.Modules.Accounting.Application;
using OpenFlowErp.Modules.Accounting.Contracts;
using OpenFlowErp.Modules.Accounting.Domain;
using OpenFlowErp.Modules.Accounting.Persistence;
using OpenFlowErp.Modules.Organization;
using OpenFlowErp.Modules.Organization.Application;

namespace OpenFlowErp.Tests.Integration.Postgres;

public sealed class PostgresAccountingTests : IClassFixture<PostgresDatabaseFixture>, IAsyncLifetime
{
    private static readonly DateOnly OpenDate = new(2027, 3, 15);
    private static readonly DateOnly ClosedDate = new(2027, 2, 10);

    private readonly PostgresDatabaseFixture _database;
    private ServiceProvider? _services;

    public PostgresAccountingTests(PostgresDatabaseFixture database) => _database = database;

    public async Task InitializeAsync()
    {
        if (string.IsNullOrEmpty(_database.ConnectionString))
        {
            return;
        }

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "PostgreSQL",
                ["Database:ConnectionString"] = _database.ConnectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPermissionAuthorization();
        services.AddDatabaseInfrastructure(configuration);
        services.AddModule<OrganizationModule>(configuration);
        services.AddModule<AccountingModule>(configuration);
        _services = services.BuildServiceProvider();

        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ModuleDatabaseMigrator>().MigrateAsync();

        await scope.ServiceProvider.GetRequiredService<OrganizationCompanyService>().UpsertSettingsAsync(
            new UpsertCompanySettingsRequest("USD", 1, "UTC", "yyyy-MM-dd", true, true));

        var fiscal = scope.ServiceProvider.GetRequiredService<FiscalCalendarService>();
        // The database is shared by every test in this class; set up the calendar only once.
        var year = (await fiscal.GetFiscalYearsAsync()).FirstOrDefault(y => y.Name == "FY2027")
            ?? await fiscal.CreateFiscalYearAsync(new CreateFiscalYearRequest("FY2027", new DateOnly(2027, 1, 1)));
        var february = year.Periods.Single(p => p.StartDate <= ClosedDate && ClosedDate <= p.EndDate);
        if (string.Equals(february.Status, "Open", StringComparison.OrdinalIgnoreCase))
        {
            await fiscal.HardClosePeriodAsync(february.Id);
        }
    }

    public async Task DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
        }
    }

    [PostgresFact]
    public async Task Migrations_Apply_AndModelHasNoPendingChanges()
    {
        await using var scope = _services!.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();

        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }

    [PostgresFact]
    public async Task ChartOfAccounts_SupportsHierarchy_AndRejectsDuplicateCodes()
    {
        var tag = Unique();
        var parent = await CreateAccountAsync($"1{tag}", "Current Assets", "Asset");
        var child = await CreateAccountAsync($"11{tag}", "Cash", "Asset", parent.Id);

        await using var scope = _services!.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();

        var tree = await accounts.GetTreeAsync(default);
        var parentNode = tree.Single(n => n.Id == parent.Id);
        Assert.Equal(child.Id, parentNode.Children.Single().Id);
        Assert.False(parentNode.IsPostable);

        var duplicate = await Assert.ThrowsAsync<AccountingDomainException>(() =>
            accounts.CreateAccountAsync(
                new CreateAccountRequest($"11{tag.ToLowerInvariant()}", "Dup", null, "Asset", null, false, null),
                default));
        Assert.Equal(AccountingErrorKind.Conflict, duplicate.Kind);

        var mismatch = await Assert.ThrowsAsync<AccountingDomainException>(() =>
            accounts.CreateAccountAsync(
                new CreateAccountRequest($"2{tag}", "Wrong type", null, "Liability", parent.Id, false, null),
                default));
        Assert.Equal(AccountingErrorKind.Validation, mismatch.Kind);

        var cycle = await Assert.ThrowsAsync<AccountingDomainException>(() =>
            accounts.UpdateAccountAsync(
                parent.Id,
                new UpdateAccountRequest("Current Assets", null, child.Id, false, null),
                default));
        Assert.Contains("circular", cycle.Message);
    }

    [PostgresFact]
    public async Task Journal_PersistsDraft_ValidatesBalanceAndPostsWithImmutability()
    {
        var (cash, revenue) = await CreatePostableAccountsAsync();

        var unbalanced = await CreateJournalAsync(OpenDate, 100m, 90m, cash, revenue);
        var ex = await Assert.ThrowsAsync<AccountingDomainException>(() => WithJournals(j => j.PostAsync(unbalanced.Id, default)));
        Assert.Contains("not balanced", ex.Message);

        var journal = await CreateJournalAsync(OpenDate, 100m, 100m, cash, revenue);
        Assert.Equal("Draft", journal.Status);
        Assert.Equal("USD", journal.CurrencyCode);
        Assert.Equal(2, journal.Lines.Count);

        var submitted = await WithJournals(j => j.SubmitAsync(journal.Id, default));
        Assert.Equal("Submitted", submitted.Status);

        var posted = await WithJournals(j => j.PostAsync(journal.Id, default));
        Assert.Equal("Posted", posted.Status);
        Assert.NotNull(posted.FiscalPeriodId);
        Assert.NotNull(posted.PostedAtUtc);

        var update = await Assert.ThrowsAsync<AccountingDomainException>(() =>
            WithJournals(j => j.UpdateJournalAsync(journal.Id, Request(OpenDate, 5m, 5m, cash, revenue), default)));
        Assert.Equal(AccountingErrorKind.Conflict, update.Kind);
        await Assert.ThrowsAsync<AccountingDomainException>(() => WithJournals(j => j.DeleteJournalAsync(journal.Id, default)));

        var reversal = await WithJournals(j => j.ReverseAsync(journal.Id, new ReverseJournalRequest(null, "test"), default));
        Assert.Equal("Posted", reversal.Status);
        Assert.Equal(journal.Id, reversal.ReversesJournalId);
        Assert.Equal(100m, reversal.Lines.Single(l => l.AccountId == cash).Credit);

        var original = (await WithJournals(j => j.GetJournalByIdAsync(journal.Id, default)))!;
        Assert.Equal("Reversed", original.Status);
        Assert.Equal(reversal.Id, original.ReversedByJournalId);

        await Assert.ThrowsAsync<AccountingDomainException>(() =>
            WithJournals(j => j.ReverseAsync(journal.Id, new ReverseJournalRequest(null, null), default)));
    }

    [PostgresFact]
    public async Task Posting_IntoClosedPeriod_IsRejected_AndJournalStaysDraft()
    {
        var (cash, revenue) = await CreatePostableAccountsAsync();
        var journal = await CreateJournalAsync(ClosedDate, 10m, 10m, cash, revenue);

        var ex = await Assert.ThrowsAsync<AccountingDomainException>(() => WithJournals(j => j.PostAsync(journal.Id, default)));
        Assert.Equal(AccountingErrorKind.Conflict, ex.Kind);

        var reloaded = (await WithJournals(j => j.GetJournalByIdAsync(journal.Id, default)))!;
        Assert.Equal("Draft", reloaded.Status);
    }

    [PostgresFact]
    public async Task Journal_RejectsControlAndGroupAccounts_ForManualEntries()
    {
        var tag = Unique();
        var (cash, _) = await CreatePostableAccountsAsync();
        var control = await CreateAccountAsync($"13{tag}", "Receivables", "Asset", null, "AccountsReceivable");
        var group = await CreateAccountAsync($"14{tag}", "Group", "Asset");
        await CreateAccountAsync($"141{tag}", "Group child", "Asset", group.Id);

        var viaControl = await Assert.ThrowsAsync<AccountingDomainException>(() =>
            CreateJournalAsync(OpenDate, 5m, 5m, control.Id, cash));
        Assert.Contains("control account", viaControl.Message);

        var viaGroup = await Assert.ThrowsAsync<AccountingDomainException>(() =>
            CreateJournalAsync(OpenDate, 5m, 5m, group.Id, cash));
        Assert.Contains("group account", viaGroup.Message);
    }

    [PostgresFact]
    public async Task ConcurrentPosting_OfSameJournal_SucceedsExactlyOnce()
    {
        var (cash, revenue) = await CreatePostableAccountsAsync();
        var journal = await CreateJournalAsync(OpenDate, 50m, 50m, cash, revenue);

        async Task<bool> TryPost()
        {
            try
            {
                await WithJournals(j => j.PostAsync(journal.Id, default));
                return true;
            }
            catch (AccountingDomainException)
            {
                return false;
            }
        }

        var results = await Task.WhenAll(TryPost(), TryPost(), TryPost());
        Assert.Equal(1, results.Count(r => r));

        await using var scope = _services!.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
        Assert.Equal(JournalStatus.Posted, (await db.JournalEntries.SingleAsync(j => j.Id == journal.Id)).Status);
    }

    [PostgresFact]
    public async Task PostingService_IsIdempotent_UsesControlAccounts_AndRollsBackWithSharedTransaction()
    {
        var tag = Unique();
        var control = await CreateAccountAsync($"15{tag}", "AR", "Asset", null, "AccountsReceivable");
        var revenue = await CreateAccountAsync($"4{tag}", "Sales", "Revenue");
        var command = new PostJournalCommand(
            OpenDate, "Subledger posting", "sales", "Invoice", Guid.NewGuid(), "INV-1",
            [new(control.Code, 25m, 0m), new(revenue.Code, 0m, 25m)]);

        // Failure after posting inside the shared transaction removes the journal.
        var key = $"rollback-{tag}";
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await using var scope = _services!.CreateAsyncScope();
            var tx = scope.ServiceProvider.GetRequiredService<IModuleTransactionCoordinator>();
            var posting = scope.ServiceProvider.GetRequiredService<IAccountingPostingService>();
            await tx.ExecuteInTransactionAsync(async token =>
            {
                await posting.PostJournalAsync(key, command, token);
                throw new InvalidOperationException("downstream failure");
            });
        });

        await using (var scope = _services!.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
            Assert.False(await db.JournalEntries.AnyAsync(j => j.IdempotencyKey == key));
        }

        PostedJournalDto first;
        PostedJournalDto replay;
        await using (var scope = _services!.CreateAsyncScope())
        {
            first = await scope.ServiceProvider.GetRequiredService<IAccountingPostingService>()
                .PostJournalAsync(key, command);
        }

        await using (var scope = _services!.CreateAsyncScope())
        {
            replay = await scope.ServiceProvider.GetRequiredService<IAccountingPostingService>()
                .PostJournalAsync(key, command);
        }

        Assert.False(first.IsReplay);
        Assert.True(replay.IsReplay);
        Assert.Equal(first.JournalEntryId, replay.JournalEntryId);
        Assert.Equal(25m, first.TotalDebit);

        await using var verify = _services!.CreateAsyncScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<AccountingDbContext>();
        Assert.Equal(1, await verifyDb.JournalEntries.CountAsync(j => j.IdempotencyKey == key));
    }

    private static string Unique() => Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    private static SaveJournalRequest Request(DateOnly date, decimal debit, decimal credit, Guid debitAccount, Guid creditAccount) =>
        new(date, "Test journal", "REF-1",
        [
            new JournalLineRequest(debitAccount, "Dr", debit, 0m),
            new JournalLineRequest(creditAccount, "Cr", 0m, credit)
        ]);

    private async Task<AccountDto> CreateAccountAsync(
        string code, string name, string type, Guid? parentId = null, string? controlType = null)
    {
        await using var scope = _services!.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AccountService>().CreateAccountAsync(
            new CreateAccountRequest(code, name, null, type, parentId, controlType is not null, controlType),
            default);
    }

    private async Task<(Guid Cash, Guid Revenue)> CreatePostableAccountsAsync()
    {
        var tag = Unique();
        var cash = await CreateAccountAsync($"10{tag}", "Cash", "Asset");
        var revenue = await CreateAccountAsync($"40{tag}", "Revenue", "Revenue");
        return (cash.Id, revenue.Id);
    }

    private Task<JournalEntryDetailDto> CreateJournalAsync(
        DateOnly date, decimal debit, decimal credit, Guid debitAccount, Guid creditAccount) =>
        WithJournals(j => j.CreateJournalAsync(Request(date, debit, credit, debitAccount, creditAccount), default));

    private async Task<T> WithJournals<T>(Func<JournalService, Task<T>> action)
    {
        await using var scope = _services!.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<JournalService>());
    }

    private async Task WithJournals(Func<JournalService, Task> action)
    {
        await using var scope = _services!.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<JournalService>());
    }
}
