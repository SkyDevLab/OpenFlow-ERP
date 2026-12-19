using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenFlowErp.Core.AI;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Accounting.Domain;
using OpenFlowErp.Modules.Accounting.Persistence;

namespace OpenFlowErp.Modules.Accounting.AI;

internal sealed class AccountingAiIntegration : IAiModuleMetadataProvider, IModuleQueryHandler
{
    public const string IntentCashBalance = "cash_balance";
    public const string IntentExpenseSummary = "expense_summary";
    public const string IntentTrialBalanceCheck = "trial_balance_check";

    private static readonly HashSet<string> SupportedIntentIds = new(StringComparer.OrdinalIgnoreCase)
    {
        IntentCashBalance,
        IntentExpenseSummary,
        IntentTrialBalanceCheck
    };

    private static readonly string[] CashKeywords = ["cash", "bank", "checking", "savings", "petty"];

    private readonly IServiceProvider _serviceProvider;
    private readonly bool _isEnabled;

    public AccountingAiIntegration(IServiceProvider serviceProvider, IOptions<DatabaseOptions> databaseOptions)
    {
        _serviceProvider = serviceProvider;
        _isEnabled = databaseOptions.Value.Provider == DatabaseProvider.PostgreSQL;
    }

    private AccountingDbContext _dbContext => _serviceProvider.GetRequiredService<AccountingDbContext>();

    public string ModuleId => AccountingPermissions.ModuleName;

    public bool CanHandle(string intent) =>
        !string.IsNullOrWhiteSpace(intent) && SupportedIntentIds.Contains(intent.Trim());

    public ModuleMetadata GetMetadata() =>
        new(
            ModuleId: AccountingPermissions.ModuleName,
            ModuleName: "Accounting",
            IsEnabled: _isEnabled,
            Description: "Chart of accounts, journal entries, general ledger, cash balances, and expense reporting.",
            BusinessTerms:
            [
                "accounting",
                "general ledger",
                "cash balance",
                "bank balance",
                "cash on hand",
                "expenses",
                "operating expenses",
                "journal entries",
                "chart of accounts"
            ],
            Entities:
            [
                new(
                    Name: "Account",
                    Description: "Chart of accounts with account type (Asset, Liability, Equity, Revenue, Expense) and normal balance.",
                    QueryableFields: ["Code", "Name", "Type", "IsActive"],
                    Relationships: ["JournalEntryLine"]),
                new(
                    Name: "JournalEntry",
                    Description: "Posted double-entry accounting journals with entry date and currency.",
                    QueryableFields: ["JournalNumber", "EntryDate", "Status", "CurrencyCode", "TotalDebit", "TotalCredit"],
                    Relationships: ["JournalEntryLine"])
            ],
            SupportedIntents:
            [
                new(
                    IntentId: IntentCashBalance,
                    Description: "Net cash and bank account balances from posted journal lines.",
                    RequiredPermission: AccountingPermissions.AccountsRead,
                    Synonyms: ["cash balance", "bank balance", "cash on hand", "cash position", "liquid cash"],
                    ExampleQuestions:
                    [
                        "What is our current cash balance?",
                        "Show cash balance by account",
                        "How much cash do we have in the bank?"
                    ],
                    AllowedFilters: ["account", "accountCode"],
                    AllowedGroupByFields: ["account"]),
                new(
                    IntentId: IntentExpenseSummary,
                    Description: "Posted expenses for a period, optionally grouped by expense account.",
                    RequiredPermission: AccountingPermissions.JournalsRead,
                    Synonyms: ["expense summary", "total expenses", "expenses", "operating expenses", "spending"],
                    ExampleQuestions:
                    [
                        "What were our total expenses last month?",
                        "Show expenses this quarter by account",
                        "How much did we spend this month?"
                    ],
                    AllowedFilters: ["account", "accountCode"],
                    AllowedGroupByFields: ["account"]),
                new(
                    IntentId: IntentTrialBalanceCheck,
                    Description: "Verify that total posted debits equal total posted credits across all general ledger accounts.",
                    RequiredPermission: AccountingPermissions.AccountsRead,
                    Synonyms: ["trial balance", "trial balance check", "debits equal credits", "gl balance", "ledger balance"],
                    ExampleQuestions:
                    [
                        "Is our trial balance balanced?",
                        "Run a trial balance check",
                        "Do total debits equal total credits?"
                    ],
                    AllowedFilters: [],
                    AllowedGroupByFields: [])
            ],
            BusinessRules:
            [
                "Cash and expense balances are calculated from posted general ledger journal lines.",
                "Asset and Expense accounts carry a normal Debit balance (Debit - Credit)."
            ]);

    public Task<AiResponseData> ExecuteAsync(
        QueryPlan plan,
        AssistantContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(context);

        return plan.Intent.Trim().ToLowerInvariant() switch
        {
            IntentCashBalance => ExecuteCashBalanceAsync(plan, context, cancellationToken),
            IntentExpenseSummary => ExecuteExpenseSummaryAsync(plan, context, cancellationToken),
            IntentTrialBalanceCheck => ExecuteTrialBalanceCheckAsync(plan, context, cancellationToken),
            _ => throw new InvalidOperationException($"Unsupported accounting AI intent '{plan.Intent}'.")
        };
    }

    private async Task<AiResponseData> ExecuteCashBalanceAsync(
        QueryPlan plan,
        AssistantContext context,
        CancellationToken cancellationToken)
    {
        var accountFilter = GetFilterValue(plan, "account", "accountCode");

        var assetAccounts = await _dbContext.Accounts
            .AsNoTracking()
            .Where(a => a.Type == AccountType.Asset)
            .Select(a => new { a.Id, a.Code, a.Name })
            .ToListAsync(cancellationToken);

        var cashAccounts = assetAccounts
            .Where(a => IsCashOrBankAccount(a.Code, a.Name))
            .ToList();

        if (!string.IsNullOrWhiteSpace(accountFilter))
        {
            cashAccounts = cashAccounts
                .Where(a => string.Equals(a.Code, accountFilter, StringComparison.OrdinalIgnoreCase)
                    || a.Name.Contains(accountFilter, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        if (cashAccounts.Count == 0)
        {
            return new AiResponseData(
                Type: AiResponseType.Metric,
                Summary: "No matching cash or bank accounts found in the chart of accounts.",
                Metric: new AiMetricData("Cash Balance", FormatMoney(0m, context.CurrencyCode), "0 accounts", context.CurrencyCode));
        }

        var cashAccountIds = cashAccounts.Select(a => a.Id).ToList();

        var lines = await (
            from l in _dbContext.JournalEntryLines.AsNoTracking()
            join j in _dbContext.JournalEntries.AsNoTracking() on l.JournalEntryId equals j.Id
            where cashAccountIds.Contains(l.AccountId)
                && (j.Status == JournalStatus.Posted || j.Status == JournalStatus.Reversed)
            select new
            {
                l.AccountId,
                l.Debit,
                l.Credit,
                j.CurrencyCode
            })
            .ToListAsync(cancellationToken);

        var currency = lines.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l.CurrencyCode))?.CurrencyCode
            ?? context.CurrencyCode;

        var byAccount = lines
            .GroupBy(l => l.AccountId)
            .ToDictionary(
                g => g.Key,
                g => new
                {
                    Debit = g.Sum(x => x.Debit),
                    Credit = g.Sum(x => x.Credit),
                    Net = g.Sum(x => x.Debit - x.Credit)
                });

        var totalCash = byAccount.Values.Sum(x => x.Net);

        if (string.Equals(plan.GroupBy, "account", StringComparison.OrdinalIgnoreCase))
        {
            var limit = ResolveLimit(plan.Limit, context.MaxRows);
            var accountRows = cashAccounts
                .Select(a =>
                {
                    var stats = byAccount.GetValueOrDefault(a.Id);
                    return new
                    {
                        a.Code,
                        a.Name,
                        Debit = stats?.Debit ?? 0m,
                        Credit = stats?.Credit ?? 0m,
                        Net = stats?.Net ?? 0m
                    };
                })
                .OrderByDescending(x => x.Net)
                .ThenBy(x => x.Code, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var rows = accountRows
                .Take(limit)
                .Select(x => (IReadOnlyList<string>)
                [
                    x.Code,
                    x.Name,
                    FormatMoney(x.Debit, currency),
                    FormatMoney(x.Credit, currency),
                    FormatMoney(x.Net, currency)
                ])
                .ToList();

            return new AiResponseData(
                Type: AiResponseType.Table,
                Summary: $"Total cash balance across {cashAccounts.Count} account(s): {FormatMoney(totalCash, currency)}.",
                Metric: new AiMetricData("Cash Balance", FormatMoney(totalCash, currency), $"{cashAccounts.Count} account(s)", currency),
                Table: new AiTableData(["Account Code", "Account Name", "Debit", "Credit", "Net Balance"], rows, accountRows.Count));
        }

        return new AiResponseData(
            Type: AiResponseType.Metric,
            Summary: $"Total cash & bank balance is {FormatMoney(totalCash, currency)} across {cashAccounts.Count} account(s).",
            Metric: new AiMetricData(
                Label: "Cash Balance",
                Value: FormatMoney(totalCash, currency),
                Subtext: $"Across {cashAccounts.Count} cash/bank account(s)",
                Unit: currency));
    }

    private async Task<AiResponseData> ExecuteExpenseSummaryAsync(
        QueryPlan plan,
        AssistantContext context,
        CancellationToken cancellationToken)
    {
        var (fromDate, toDate) = ResolveDateRange(plan, context.TodayUtc);
        var accountFilter = GetFilterValue(plan, "account", "accountCode");

        var expenseAccounts = await _dbContext.Accounts
            .AsNoTracking()
            .Where(a => a.Type == AccountType.Expense)
            .Select(a => new { a.Id, a.Code, a.Name })
            .ToListAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(accountFilter))
        {
            expenseAccounts = expenseAccounts
                .Where(a => string.Equals(a.Code, accountFilter, StringComparison.OrdinalIgnoreCase)
                    || a.Name.Contains(accountFilter, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        if (expenseAccounts.Count == 0)
        {
            return new AiResponseData(
                Type: AiResponseType.Metric,
                Summary: $"No matching expense accounts found for {fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd}.",
                Metric: new AiMetricData("Total Expenses", FormatMoney(0m, context.CurrencyCode), "0 accounts", context.CurrencyCode));
        }

        var expenseAccountIds = expenseAccounts.Select(a => a.Id).ToList();

        var lines = await (
            from l in _dbContext.JournalEntryLines.AsNoTracking()
            join j in _dbContext.JournalEntries.AsNoTracking() on l.JournalEntryId equals j.Id
            where expenseAccountIds.Contains(l.AccountId)
                && j.EntryDate >= fromDate
                && j.EntryDate <= toDate
                && (j.Status == JournalStatus.Posted || j.Status == JournalStatus.Reversed)
            select new
            {
                l.AccountId,
                l.Debit,
                l.Credit,
                j.CurrencyCode
            })
            .ToListAsync(cancellationToken);

        var currency = lines.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l.CurrencyCode))?.CurrencyCode
            ?? context.CurrencyCode;

        var byAccount = lines
            .GroupBy(l => l.AccountId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Debit - x.Credit));

        var totalExpenses = byAccount.Values.Sum();

        if (string.Equals(plan.GroupBy, "account", StringComparison.OrdinalIgnoreCase))
        {
            var limit = ResolveLimit(plan.Limit, context.MaxRows);
            var accountRows = expenseAccounts
                .Select(a => new
                {
                    a.Code,
                    a.Name,
                    Expense = byAccount.GetValueOrDefault(a.Id, 0m)
                })
                .Where(x => x.Expense != 0m)
                .OrderByDescending(x => x.Expense)
                .ThenBy(x => x.Code, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var rows = accountRows
                .Take(limit)
                .Select(x => (IReadOnlyList<string>)
                [
                    x.Code,
                    x.Name,
                    FormatMoney(x.Expense, currency)
                ])
                .ToList();

            return new AiResponseData(
                Type: AiResponseType.Table,
                Summary: $"Total posted expenses from {fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd}: {FormatMoney(totalExpenses, currency)} across {accountRows.Count} account(s).",
                Metric: new AiMetricData("Total Expenses", FormatMoney(totalExpenses, currency), $"{fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd}", currency),
                Table: new AiTableData(["Account Code", "Account Name", "Net Expense"], rows, accountRows.Count));
        }

        return new AiResponseData(
            Type: AiResponseType.Metric,
            Summary: $"Total posted expenses from {fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd} are {FormatMoney(totalExpenses, currency)}.",
            Metric: new AiMetricData(
                Label: "Total Expenses",
                Value: FormatMoney(totalExpenses, currency),
                Subtext: $"{fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd}",
                Unit: currency));
    }

    private async Task<AiResponseData> ExecuteTrialBalanceCheckAsync(
        QueryPlan plan,
        AssistantContext context,
        CancellationToken cancellationToken)
    {
        var accounts = await _dbContext.Accounts
            .AsNoTracking()
            .Select(a => new { a.Id, a.Code, a.Name, a.Type })
            .ToListAsync(cancellationToken);

        var lines = await (
            from l in _dbContext.JournalEntryLines.AsNoTracking()
            join j in _dbContext.JournalEntries.AsNoTracking() on l.JournalEntryId equals j.Id
            where j.Status == JournalStatus.Posted || j.Status == JournalStatus.Reversed
            select new
            {
                l.AccountId,
                l.Debit,
                l.Credit,
                j.CurrencyCode
            })
            .ToListAsync(cancellationToken);

        var currency = lines.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l.CurrencyCode))?.CurrencyCode
            ?? context.CurrencyCode;

        var totalDebit = lines.Sum(l => l.Debit);
        var totalCredit = lines.Sum(l => l.Credit);
        var difference = totalDebit - totalCredit;
        var isBalanced = totalDebit == totalCredit;

        var byAccount = lines
            .GroupBy(l => l.AccountId)
            .ToDictionary(
                g => g.Key,
                g => new
                {
                    Debit = g.Sum(x => x.Debit),
                    Credit = g.Sum(x => x.Credit)
                });

        var accountRows = accounts
            .Select(a =>
            {
                var stats = byAccount.GetValueOrDefault(a.Id);
                var debit = stats?.Debit ?? 0m;
                var credit = stats?.Credit ?? 0m;
                return new
                {
                    a.Code,
                    a.Name,
                    a.Type,
                    Debit = debit,
                    Credit = credit,
                    Net = debit - credit
                };
            })
            .Where(x => x.Debit != 0m || x.Credit != 0m)
            .OrderBy(x => x.Code, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var limit = ResolveLimit(plan.Limit, context.MaxRows);
        var rows = accountRows
            .Take(limit)
            .Select(x => (IReadOnlyList<string>)
            [
                x.Code,
                x.Name,
                x.Type.ToString(),
                FormatMoney(x.Debit, currency),
                FormatMoney(x.Credit, currency),
                FormatMoney(x.Net, currency)
            ])
            .ToList();

        var statusLabel = isBalanced ? "Balanced" : "Unbalanced";
        var summary = isBalanced
            ? $"Trial balance is Balanced. Total Debits = Total Credits = {FormatMoney(totalDebit, currency)} across {accountRows.Count} active account(s)."
            : $"Trial balance is Unbalanced! Total Debits: {FormatMoney(totalDebit, currency)}, Total Credits: {FormatMoney(totalCredit, currency)} (difference: {FormatMoney(Math.Abs(difference), currency)}).";

        return new AiResponseData(
            Type: AiResponseType.Table,
            Summary: summary,
            Metric: new AiMetricData(
                Label: "Trial Balance",
                Value: statusLabel,
                Subtext: $"Debits: {FormatMoney(totalDebit, currency)} | Credits: {FormatMoney(totalCredit, currency)}",
                Unit: currency),
            Table: new AiTableData(
                Columns: ["Account Code", "Account Name", "Type", "Debit", "Credit", "Net (Dr - Cr)"],
                Rows: rows,
                TotalCount: accountRows.Count),
            ActionUrl: "/accounting/reports/trial-balance",
            ActionLabel: "Open Trial Balance");
    }

    private static bool IsCashOrBankAccount(string code, string name) =>
        code.StartsWith("10", StringComparison.Ordinal)
        || CashKeywords.Any(keyword => name.Contains(keyword, StringComparison.OrdinalIgnoreCase));

    private static (DateOnly FromDate, DateOnly ToDate) ResolveDateRange(QueryPlan plan, DateOnly today)
    {
        if (plan.FromDate.HasValue || plan.ToDate.HasValue)
        {
            var from = plan.FromDate ?? new DateOnly(today.Year, today.Month, 1);
            var to = plan.ToDate ?? today;
            return from <= to ? (from, to) : (to, from);
        }

        var firstOfMonth = new DateOnly(today.Year, today.Month, 1);
        var quarterStartMonth = ((today.Month - 1) / 3) * 3 + 1;
        var firstOfQuarter = new DateOnly(today.Year, quarterStartMonth, 1);

        return plan.Period?.Trim().ToLowerInvariant() switch
        {
            "today" => (today, today),
            "previous_month" or "last_month" => (firstOfMonth.AddMonths(-1), firstOfMonth.AddDays(-1)),
            "this_quarter" or "current_quarter" => (firstOfQuarter, today),
            "previous_quarter" or "last_quarter" => (firstOfQuarter.AddMonths(-3), firstOfQuarter.AddDays(-1)),
            "this_year" or "current_year" or "ytd" => (new DateOnly(today.Year, 1, 1), today),
            "last_30_days" => (today.AddDays(-30), today),
            "last_90_days" => (today.AddDays(-90), today),
            _ => (firstOfMonth, today)
        };
    }

    private static string? GetFilterValue(QueryPlan plan, params string[] fieldNames)
    {
        foreach (var filter in plan.Filters)
        {
            if (fieldNames.Any(f => string.Equals(filter.Field, f, StringComparison.OrdinalIgnoreCase))
                && !string.IsNullOrWhiteSpace(filter.Value))
            {
                return filter.Value.Trim();
            }
        }

        return null;
    }

    private static int ResolveLimit(int? requestedLimit, int maxRows)
    {
        var clampedMax = Math.Max(1, maxRows);
        return requestedLimit.HasValue
            ? Math.Clamp(requestedLimit.Value, 1, clampedMax)
            : clampedMax;
    }

    private static string FormatMoney(decimal amount, string currencyCode) =>
        string.Format(CultureInfo.InvariantCulture, "{0:N2} {1}", amount, currencyCode);
}
