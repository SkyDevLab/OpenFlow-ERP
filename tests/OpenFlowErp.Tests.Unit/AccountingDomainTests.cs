using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Modules.Accounting.Application;
using OpenFlowErp.Modules.Accounting.Contracts;
using OpenFlowErp.Modules.Accounting.Domain;
using OpenFlowErp.Modules.Accounting.Persistence;
using OpenFlowErp.Modules.Organization.Contracts;

namespace OpenFlowErp.Tests.Unit;

public sealed class AccountingDomainTests
{
    private static readonly Guid Cash = Guid.NewGuid();
    private static readonly Guid Revenue = Guid.NewGuid();

    private static JournalEntry Draft(decimal debit = 100m, decimal credit = 100m) =>
        JournalEntry.CreateDraft(
            "JE-1", new DateOnly(2027, 3, 1), "USD", "Test", null, "manual", null, null, null,
            [new JournalLineInput(Cash, null, debit, 0m), new JournalLineInput(Revenue, null, 0m, credit)]);

    [Fact]
    public void Draft_CanBeUnbalanced_ButCannotBeSubmittedOrPosted()
    {
        var journal = Draft(100m, 90m);

        Assert.False(journal.IsBalanced);
        Assert.Throws<AccountingDomainException>(journal.Submit);
        Assert.Throws<AccountingDomainException>(() => journal.Post(Guid.NewGuid(), DateTimeOffset.UtcNow));
    }

    [Fact]
    public void PostedJournal_IsImmutable_AndCanOnlyBeReversedOnce()
    {
        var journal = Draft();
        journal.Post(Guid.NewGuid(), DateTimeOffset.UtcNow);

        Assert.Equal(JournalStatus.Posted, journal.Status);
        Assert.Throws<AccountingDomainException>(() => journal.UpdateDraft(
            new DateOnly(2027, 3, 2), "x", null, [new JournalLineInput(Cash, null, 1m, 0m), new JournalLineInput(Revenue, null, 0m, 1m)]));
        Assert.Throws<AccountingDomainException>(journal.EnsureDeletable);
        Assert.Throws<AccountingDomainException>(journal.RevertToDraft);

        journal.MarkReversed(Guid.NewGuid());
        Assert.Equal(JournalStatus.Reversed, journal.Status);
        Assert.Throws<AccountingDomainException>(() => journal.MarkReversed(Guid.NewGuid()));
        Assert.Throws<AccountingDomainException>(() => journal.Post(Guid.NewGuid(), DateTimeOffset.UtcNow));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 5)]
    [InlineData(-1, 0)]
    [InlineData(1.00001, 0)]
    public void Line_RequiresExactlyOneSidePositive_WithValidPrecision(double debit, double credit)
    {
        Assert.Throws<AccountingDomainException>(() => JournalEntry.CreateDraft(
            "JE-2", new DateOnly(2027, 3, 1), "USD", "Test", null, "manual", null, null, null,
            [new JournalLineInput(Cash, null, (decimal)debit, (decimal)credit)]));
    }

    [Fact]
    public void Account_NormalizesCode_DerivesNormalBalance_AndValidatesControlType()
    {
        var account = Account.Create(" 1000-a ", "Cash", null, AccountType.Asset, null, false, null);

        Assert.Equal("1000-A", account.Code);
        Assert.Equal(NormalBalance.Debit, account.NormalBalance);
        Assert.Equal(NormalBalance.Credit, Account.NormalBalanceFor(AccountType.Revenue));
        Assert.Throws<AccountingDomainException>(() =>
            Account.Create("1100", "AR", null, AccountType.Asset, null, true, null));
        Assert.Throws<AccountingDomainException>(() => Account.NormalizeCode("bad code"));
    }

    [Fact]
    public async Task JournalService_ReverseAsync_RejectsReversalJournal_AndSubledgerJournal()
    {
        await using var harness = await AccountingTestHarness.CreateAsync();
        var (cash, revenue) = await harness.SeedAccountsAsync();
        var service = harness.CreateJournalService();

        var original = JournalEntry.CreateDraft(
            "JE-100", new DateOnly(2027, 1, 10), "USD", "Manual entry", null, "manual", null, null, null,
            [new JournalLineInput(cash.Id, null, 50m, 0m), new JournalLineInput(revenue.Id, null, 0m, 50m)]);
        original.Post(harness.Period1.Id, DateTimeOffset.UtcNow);

        var reversal = JournalEntry.CreateDraft(
            "JE-101", new DateOnly(2027, 1, 11), "USD", "Reversal", null, "manual", null, null, null,
            [new JournalLineInput(cash.Id, null, 0m, 50m), new JournalLineInput(revenue.Id, null, 50m, 0m)]);
        reversal.LinkAsReversalOf(original.Id, "mistake");
        reversal.Post(harness.Period1.Id, DateTimeOffset.UtcNow);
        original.MarkReversed(reversal.Id);

        var subledger = JournalEntry.CreateDraft(
            "JE-102", new DateOnly(2027, 1, 12), "USD", "AP bill", null, "purchasing", "Bill", Guid.NewGuid(), null,
            [new JournalLineInput(cash.Id, null, 25m, 0m), new JournalLineInput(revenue.Id, null, 0m, 25m)]);
        subledger.Post(harness.Period1.Id, DateTimeOffset.UtcNow);

        harness.Db.JournalEntries.AddRange(original, reversal, subledger);
        await harness.Db.SaveChangesAsync();

        var exReversal = await Assert.ThrowsAsync<AccountingDomainException>(
            () => service.ReverseAsync(reversal.Id, new ReverseJournalRequest(null, "again"), CancellationToken.None));
        Assert.Equal(AccountingErrorKind.Conflict, exReversal.Kind);

        var exReversalContract = await Assert.ThrowsAsync<AccountingDomainException>(
            () => service.ReverseJournalAsync(reversal.Id, new ReverseJournalCommand("again"), CancellationToken.None));
        Assert.Equal(AccountingErrorKind.Conflict, exReversalContract.Kind);

        var exSubledger = await Assert.ThrowsAsync<AccountingDomainException>(
            () => service.ReverseAsync(subledger.Id, new ReverseJournalRequest(null, "manual try"), CancellationToken.None));
        Assert.Equal(AccountingErrorKind.Conflict, exSubledger.Kind);
    }

    [Fact]
    public async Task JournalService_PostJournalAsync_RejectsNullLines()
    {
        await using var harness = await AccountingTestHarness.CreateAsync();
        var service = harness.CreateJournalService();

        var command = new PostJournalCommand(
            new DateOnly(2027, 1, 15),
            "Test",
            "sales",
            "Invoice",
            Guid.NewGuid(),
            null,
            null!);

        var ex = await Assert.ThrowsAsync<AccountingDomainException>(
            () => service.PostJournalAsync("idem-1", command, CancellationToken.None));
        Assert.Equal("Journal entry must have at least two lines.", ex.Message);
    }

    [Fact]
    public async Task AccountService_EnforcesControlAccountHierarchyInvariants()
    {
        await using var harness = await AccountingTestHarness.CreateAsync();
        var service = new AccountService(harness.Db);

        var control = await service.CreateAccountAsync(
            new CreateAccountRequest("1200", "AR Control", null, "Asset", null, true, "AccountsReceivable"),
            CancellationToken.None);

        var childOfControlEx = await Assert.ThrowsAsync<AccountingDomainException>(
            () => service.CreateAccountAsync(
                new CreateAccountRequest("1210", "Sub AR", null, "Asset", control.Id, false, null),
                CancellationToken.None));
        Assert.Equal(AccountingErrorKind.Conflict, childOfControlEx.Kind);

        var group = await service.CreateAccountAsync(
            new CreateAccountRequest("1300", "Group Asset", null, "Asset", null, false, null),
            CancellationToken.None);
        await service.CreateAccountAsync(
            new CreateAccountRequest("1310", "Child Asset", null, "Asset", group.Id, false, null),
            CancellationToken.None);

        var markControlEx = await Assert.ThrowsAsync<AccountingDomainException>(
            () => service.UpdateAccountAsync(
                group.Id,
                new UpdateAccountRequest("Group Asset", null, null, true, "AccountsReceivable"),
                CancellationToken.None));
        Assert.Equal(AccountingErrorKind.Conflict, markControlEx.Kind);
    }

    [Fact]
    public async Task FinancialReportingService_ValidatesDateRange_AndComputesPeriodOpeningAndClosingBalances()
    {
        await using var harness = await AccountingTestHarness.CreateAsync();
        var (cash, revenue) = await harness.SeedAccountsAsync();
        var service = new FinancialReportingService(harness.Db, harness.Organization);

        await Assert.ThrowsAsync<AccountingDomainException>(
            () => service.GetGeneralLedgerAsync(cash.Id, new DateOnly(2027, 2, 10), new DateOnly(2027, 2, 1), null));
        await Assert.ThrowsAsync<AccountingDomainException>(
            () => service.GetTrialBalanceAsync(new DateOnly(2027, 2, 10), new DateOnly(2027, 2, 1), null));

        var p1Entry = JournalEntry.CreateDraft(
            "JE-P1", new DateOnly(2027, 1, 15), "USD", "Jan Sale", null, "manual", null, null, null,
            [new JournalLineInput(cash.Id, null, 100m, 0m), new JournalLineInput(revenue.Id, null, 0m, 100m)]);
        p1Entry.Post(harness.Period1.Id, DateTimeOffset.UtcNow);

        var p2Entry = JournalEntry.CreateDraft(
            "JE-P2", new DateOnly(2027, 2, 10), "USD", "Feb Sale", null, "manual", null, null, null,
            [new JournalLineInput(cash.Id, null, 40m, 0m), new JournalLineInput(revenue.Id, null, 0m, 40m)]);
        p2Entry.Post(harness.Period2.Id, DateTimeOffset.UtcNow);

        harness.Db.JournalEntries.AddRange(p1Entry, p2Entry);
        await harness.Db.SaveChangesAsync();

        var gl = await service.GetGeneralLedgerAsync(cash.Id, null, null, harness.Period2.Id);
        Assert.Equal(100m, gl.OpeningBalance);
        Assert.Equal(40m, gl.TotalDebit);
        Assert.Equal(0m, gl.TotalCredit);
        Assert.Equal(140m, gl.ClosingBalance);
        Assert.Single(gl.Lines.Items);

        var tb = await service.GetTrialBalanceAsync(null, null, harness.Period2.Id);
        var cashRow = Assert.Single(tb.Rows, r => r.AccountId == cash.Id);
        Assert.Equal(100m, cashRow.OpeningDebit);
        Assert.Equal(40m, cashRow.PeriodDebit);
        Assert.Equal(140m, cashRow.ClosingDebit);
        Assert.True(tb.IsBalanced);
    }

    private sealed class AccountingTestHarness : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;

        public PostgresAccountingDbContext Db { get; }
        public StubOrganizationQueryService Organization { get; } = new();
        public FiscalPeriodDto Period1 => Organization.Period1;
        public FiscalPeriodDto Period2 => Organization.Period2;

        private AccountingTestHarness(SqliteConnection connection, PostgresAccountingDbContext db)
        {
            _connection = connection;
            Db = db;
        }

        public static async Task<AccountingTestHarness> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<PostgresAccountingDbContext>()
                .UseSqlite(connection)
                .Options;
            var db = new PostgresAccountingDbContext(options);
            var script = db.Database.GenerateCreateScript();
            // SQLite stores decimal as TEXT, where '0' > 0 evaluates to true in CHECK constraints.
            script = System.Text.RegularExpressions.Regex.Replace(
                script,
                @",\s*CONSTRAINT\s+""ck_journal_entry_lines_amounts""\s+CHECK\s*\([^\r\n]+\)",
                string.Empty);
            await db.Database.ExecuteSqlRawAsync(script);
            return new AccountingTestHarness(connection, db);
        }

        public async Task<(Account Cash, Account Revenue)> SeedAccountsAsync()
        {
            var cash = Account.Create("1000", "Cash", null, AccountType.Asset, null, false, null);
            var revenue = Account.Create("4000", "Revenue", null, AccountType.Revenue, null, false, null);
            Db.Accounts.AddRange(cash, revenue);
            await Db.SaveChangesAsync();
            return (cash, revenue);
        }

        public JournalService CreateJournalService() =>
            new(Db, Organization, new StubNumberSequenceService(), new StubTransactionCoordinator());

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }

    private sealed class StubOrganizationQueryService : IOrganizationQueryService
    {
        public FiscalPeriodDto Period1 { get; } = new(
            Guid.NewGuid(), Guid.NewGuid(), 1, "2027-01",
            new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31), false, "Open");

        public FiscalPeriodDto Period2 { get; } = new(
            Guid.NewGuid(), Guid.NewGuid(), 2, "2027-02",
            new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28), false, "Open");

        public Task<CompanyProfileDto?> GetCompanyProfileAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<CompanyProfileDto?>(null);

        public Task<CompanySettingsDto?> GetCompanySettingsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<CompanySettingsDto?>(
                new CompanySettingsDto(Guid.NewGuid(), "USD", 1, "UTC", "yyyy-MM-dd", false, true));

        public Task<FiscalPeriodDto?> GetFiscalPeriodForDateAsync(DateOnly date, CancellationToken cancellationToken = default) =>
            Task.FromResult<FiscalPeriodDto?>(
                date >= Period1.StartDate && date <= Period1.EndDate ? Period1 :
                date >= Period2.StartDate && date <= Period2.EndDate ? Period2 : null);

        public Task<FiscalPeriodDto?> GetFiscalPeriodByIdAsync(Guid fiscalPeriodId, CancellationToken cancellationToken = default) =>
            Task.FromResult<FiscalPeriodDto?>(
                fiscalPeriodId == Period1.Id ? Period1 :
                fiscalPeriodId == Period2.Id ? Period2 : null);
    }

    private sealed class StubNumberSequenceService : INumberSequenceService
    {
        private int _seq;

        public Task<AllocatedDocumentNumber> AllocateNextAsync(
            string documentType, DateOnly? documentDate = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AllocatedDocumentNumber(documentType, $"{documentType}-{++_seq}", _seq));
    }

    private sealed class StubTransactionCoordinator : IModuleTransactionCoordinator
    {
        public bool HasActiveTransaction => false;

        public Task<IModuleTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task ExecuteInTransactionAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default) =>
            action(cancellationToken);

        public Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken = default) =>
            action(cancellationToken);
    }
}
