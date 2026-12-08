using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Accounting;
using OpenFlowErp.Modules.Accounting.Application;
using OpenFlowErp.Modules.Organization;
using OpenFlowErp.Modules.Organization.Application;

namespace OpenFlowErp.Tests.Integration.Postgres;

public sealed class PostgresFinancialReportingTests : IClassFixture<PostgresDatabaseFixture>, IAsyncLifetime
{
    private static readonly DateOnly March05 = new(2027, 3, 5);
    private static readonly DateOnly March10 = new(2027, 3, 10);
    private static readonly DateOnly March15 = new(2027, 3, 15);
    private static readonly DateOnly March20 = new(2027, 3, 20);
    private static readonly DateOnly April05 = new(2027, 4, 5);

    private readonly PostgresDatabaseFixture _database;
    private ServiceProvider? _services;
    private Guid _marchPeriodId;
    private Guid _aprilPeriodId;

    public PostgresFinancialReportingTests(PostgresDatabaseFixture database) => _database = database;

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
        services.TryAddScoped<FinancialReportingService>();
        _services = services.BuildServiceProvider();

        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ModuleDatabaseMigrator>().MigrateAsync();

        await scope.ServiceProvider.GetRequiredService<OrganizationCompanyService>().UpsertSettingsAsync(
            new UpsertCompanySettingsRequest("USD", 1, "UTC", "yyyy-MM-dd", true, true));

        var fiscal = scope.ServiceProvider.GetRequiredService<FiscalCalendarService>();
        var year = (await fiscal.GetFiscalYearsAsync()).FirstOrDefault(y => y.Name == "FY2027")
            ?? await fiscal.CreateFiscalYearAsync(new CreateFiscalYearRequest("FY2027", new DateOnly(2027, 1, 1)));

        _marchPeriodId = year.Periods.Single(p => p.StartDate <= March15 && March15 <= p.EndDate).Id;
        _aprilPeriodId = year.Periods.Single(p => p.StartDate <= April05 && April05 <= p.EndDate).Id;
    }

    public async Task DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
        }
    }

    [PostgresFact]
    public async Task GeneralLedger_ComputesOpeningMovementClosing_AndExcludesDraftAndSubmitted()
    {
        var tag = Unique();
        var cash = await CreateAccountAsync($"10{tag}", $"Cash {tag}", "Asset");
        var revenue = await CreateAccountAsync($"40{tag}", $"Revenue {tag}", "Revenue");
        var expense = await CreateAccountAsync($"50{tag}", $"Expense {tag}", "Expense");

        // Opening movement before March 10
        await CreateAndPostAsync(March05, "Opening sale", cash, revenue, 1000m);

        // Period movements in [March 10, March 20]
        await CreateAndPostAsync(March10, "Period sale", cash, revenue, 500m);
        await CreateAndPostAsync(March15, "Period expense", expense, cash, 200m);

        // Draft and Submitted journals must be excluded
        await CreateDraftAsync(March15, "Draft entry", cash, revenue, 999m);
        var submitted = await CreateDraftAsync(March15, "Submitted entry", cash, revenue, 888m);
        await WithJournals(j => j.SubmitAsync(submitted.Id, default));

        await using var scope = _services!.CreateAsyncScope();
        var reports = scope.ServiceProvider.GetRequiredService<FinancialReportingService>();

        var cashGl = await reports.GetGeneralLedgerAsync(cash, March10, March20, null, 1, 50, default);
        Assert.Equal("Debit", cashGl.NormalBalance);
        Assert.Equal("USD", cashGl.CurrencyCode);
        Assert.Equal(1000m, cashGl.OpeningBalance);
        Assert.Equal(500m, cashGl.TotalDebit);
        Assert.Equal(200m, cashGl.TotalCredit);
        Assert.Equal(1300m, cashGl.ClosingBalance);
        Assert.Equal(2, cashGl.Lines.TotalCount);
        Assert.Equal(1500m, cashGl.Lines.Items[0].RunningBalance);
        Assert.Equal(1300m, cashGl.Lines.Items[1].RunningBalance);

        var revGl = await reports.GetGeneralLedgerAsync(revenue, March10, March20, null, 1, 50, default);
        Assert.Equal("Credit", revGl.NormalBalance);
        Assert.Equal(1000m, revGl.OpeningBalance);
        Assert.Equal(0m, revGl.TotalDebit);
        Assert.Equal(500m, revGl.TotalCredit);
        Assert.Equal(1500m, revGl.ClosingBalance);
        Assert.Single(revGl.Lines.Items);
        Assert.Equal(1500m, revGl.Lines.Items[0].RunningBalance);
    }

    [PostgresFact]
    public async Task GeneralLedger_IncludesReversedAndReversal_AndSupportsPeriodAndPaging()
    {
        var tag = Unique();
        var cash = await CreateAccountAsync($"11{tag}", $"Cash {tag}", "Asset");
        var revenue = await CreateAccountAsync($"41{tag}", $"Revenue {tag}", "Revenue");

        var posted = await CreateAndPostAsync(March10, "Original sale", cash, revenue, 300m);
        await WithJournals(j => j.ReverseAsync(posted.Id, new ReverseJournalRequest(March15, "Duplicate"), default));
        await CreateAndPostAsync(April05, "April sale", cash, revenue, 450m);

        await using var scope = _services!.CreateAsyncScope();
        var reports = scope.ServiceProvider.GetRequiredService<FinancialReportingService>();

        var marchPage2 = await reports.GetGeneralLedgerAsync(
            cash, null, null, _marchPeriodId, page: 2, pageSize: 1, default);

        Assert.Equal(2, marchPage2.Lines.TotalCount);
        Assert.Equal(300m, marchPage2.TotalDebit);
        Assert.Equal(300m, marchPage2.TotalCredit);
        Assert.Equal(0m, marchPage2.ClosingBalance);
        var secondLine = Assert.Single(marchPage2.Lines.Items);
        Assert.Equal(300m, secondLine.Credit);
        Assert.Equal(0m, secondLine.RunningBalance);

        var aprilGl = await reports.GetGeneralLedgerAsync(
            cash, null, null, _aprilPeriodId, page: 1, pageSize: 50, default);
        Assert.Equal(450m, aprilGl.TotalDebit);
        Assert.Equal(0m, aprilGl.TotalCredit);
        Assert.Equal(450m, aprilGl.ClosingBalance);
    }

    [PostgresFact]
    public async Task TrialBalance_BalancesDebitsAndCredits_AndFiltersByDateAndZeroBalances()
    {
        var tag = Unique();
        var cash = await CreateAccountAsync($"12{tag}", $"Cash {tag}", "Asset");
        var revenue = await CreateAccountAsync($"42{tag}", $"Revenue {tag}", "Revenue");
        var expense = await CreateAccountAsync($"52{tag}", $"Expense {tag}", "Expense");
        var unused = await CreateAccountAsync($"62{tag}", $"Unused {tag}", "Expense");

        await CreateAndPostAsync(March05, "Opening", cash, revenue, 700m);
        await CreateAndPostAsync(March15, "March exp", expense, cash, 250m);
        await CreateDraftAsync(March15, "Draft ignored", cash, revenue, 9999m);

        await using var scope = _services!.CreateAsyncScope();
        var reports = scope.ServiceProvider.GetRequiredService<FinancialReportingService>();

        var tb = await reports.GetTrialBalanceAsync(March10, March20, null, includeZeroBalances: false, default);
        Assert.True(tb.IsBalanced);
        Assert.Equal(tb.TotalOpeningDebit, tb.TotalOpeningCredit);
        Assert.Equal(tb.TotalPeriodDebit, tb.TotalPeriodCredit);
        Assert.Equal(tb.TotalClosingDebit, tb.TotalClosingCredit);
        Assert.DoesNotContain(tb.Rows, r => r.AccountId == unused);

        var cashRow = tb.Rows.Single(r => r.AccountId == cash);
        Assert.Equal(700m, cashRow.OpeningDebit);
        Assert.Equal(0m, cashRow.OpeningCredit);
        Assert.Equal(0m, cashRow.PeriodDebit);
        Assert.Equal(250m, cashRow.PeriodCredit);
        Assert.Equal(450m, cashRow.ClosingDebit);
        Assert.Equal(0m, cashRow.ClosingCredit);

        var tbWithZeros = await reports.GetTrialBalanceAsync(March10, March20, null, includeZeroBalances: true, default);
        var unusedRow = tbWithZeros.Rows.Single(r => r.AccountId == unused);
        Assert.Equal(0m, unusedRow.ClosingDebit);
        Assert.Equal(0m, unusedRow.ClosingCredit);

        var marchPeriodTb = await reports.GetTrialBalanceAsync(null, null, _marchPeriodId, includeZeroBalances: false, default);
        Assert.True(marchPeriodTb.IsBalanced);
        Assert.Equal(marchPeriodTb.TotalClosingDebit, marchPeriodTb.TotalClosingCredit);
    }

    private async Task<Guid> CreateAccountAsync(string code, string name, string type)
    {
        await using var scope = _services!.CreateAsyncScope();
        var dto = await scope.ServiceProvider.GetRequiredService<AccountService>().CreateAccountAsync(
            new CreateAccountRequest(code, name, null, type, null, false, null), default);
        return dto.Id;
    }

    private async Task<JournalEntryDetailDto> CreateDraftAsync(
        DateOnly date, string description, Guid debitAccount, Guid creditAccount, decimal amount)
    {
        return await WithJournals(j => j.CreateJournalAsync(
            new SaveJournalRequest(date, description, null,
            [
                new JournalLineRequest(debitAccount, "Debit line", amount, 0m),
                new JournalLineRequest(creditAccount, "Credit line", 0m, amount)
            ]), default));
    }

    private async Task<JournalEntryDetailDto> CreateAndPostAsync(
        DateOnly date, string description, Guid debitAccount, Guid creditAccount, decimal amount)
    {
        var draft = await CreateDraftAsync(date, description, debitAccount, creditAccount, amount);
        return await WithJournals(j => j.PostAsync(draft.Id, default));
    }

    private async Task<T> WithJournals<T>(Func<JournalService, Task<T>> action)
    {
        await using var scope = _services!.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<JournalService>());
    }

    private static string Unique() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
}
