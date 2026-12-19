using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenFlowErp.Core.AI;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Purchasing.Domain;
using OpenFlowErp.Modules.Purchasing.Persistence;

namespace OpenFlowErp.Modules.Purchasing.AI;

internal sealed class PurchasingAiIntegration : IAiModuleMetadataProvider, IModuleQueryHandler
{
    public const string IntentPendingPurchaseOrders = "pending_purchase_orders";
    public const string IntentPurchasesSummary = "purchases_summary";
    public const string IntentOutstandingPayables = "outstanding_payables";

    private static readonly HashSet<string> SupportedIntentIds = new(StringComparer.OrdinalIgnoreCase)
    {
        IntentPendingPurchaseOrders,
        IntentPurchasesSummary,
        IntentOutstandingPayables
    };

    private readonly IServiceProvider _serviceProvider;
    private readonly bool _isEnabled;

    public PurchasingAiIntegration(IServiceProvider serviceProvider, IOptions<DatabaseOptions> databaseOptions)
    {
        _serviceProvider = serviceProvider;
        _isEnabled = databaseOptions.Value.Provider == DatabaseProvider.PostgreSQL;
    }

    private PurchasingDbContext _dbContext => _serviceProvider.GetRequiredService<PurchasingDbContext>();

    public string ModuleId => PurchasingPermissions.ModuleName;

    public bool CanHandle(string intent) =>
        !string.IsNullOrWhiteSpace(intent) && SupportedIntentIds.Contains(intent.Trim());

    public ModuleMetadata GetMetadata() =>
        new(
            ModuleId: PurchasingPermissions.ModuleName,
            ModuleName: "Purchasing & Procurement",
            IsEnabled: _isEnabled,
            Description: "Suppliers, purchase orders, goods receipts, purchase bills, and accounts payable.",
            BusinessTerms:
            [
                "purchasing",
                "procurement",
                "purchase orders",
                "PO",
                "suppliers",
                "vendors",
                "purchase bills",
                "accounts payable",
                "payables"
            ],
            Entities:
            [
                new(
                    Name: "PurchaseOrder",
                    Description: "Purchase orders placed with suppliers.",
                    QueryableFields: ["OrderNumber", "SupplierName", "Status", "OrderDate", "ExpectedDate", "GrandTotal", "CurrencyCode"],
                    Relationships: ["Supplier", "GoodsReceipt"]),
                new(
                    Name: "PurchaseBill",
                    Description: "Supplier bills tracking grand total, paid amount, and outstanding payables.",
                    QueryableFields: ["BillNumber", "SupplierName", "BillDate", "DueDate", "Status", "GrandTotal", "OutstandingAmount", "CurrencyCode"],
                    Relationships: ["Supplier", "PurchaseOrder"])
            ],
            SupportedIntents:
            [
                new(
                    IntentId: IntentPendingPurchaseOrders,
                    Description: "Purchase orders in Draft, Submitted, or PartiallyReceived status.",
                    RequiredPermission: PurchasingPermissions.OrdersRead,
                    Synonyms: ["pending purchase orders", "open POs", "open purchase orders", "pending POs", "unreceived orders"],
                    ExampleQuestions:
                    [
                        "What purchase orders are pending?",
                        "Show open POs",
                        "Which purchase orders are awaiting receipt?"
                    ],
                    AllowedFilters: ["supplier", "status"],
                    AllowedGroupByFields: []),
                new(
                    IntentId: IntentPurchasesSummary,
                    Description: "Total purchases and bill count for a period.",
                    RequiredPermission: PurchasingPermissions.BillsRead,
                    Synonyms: ["purchases summary", "total purchases", "spend", "purchasing spend", "bill summary"],
                    ExampleQuestions:
                    [
                        "What were our total purchases last month?",
                        "Show purchasing spend this quarter"
                    ],
                    AllowedFilters: ["supplier"],
                    AllowedGroupByFields: ["month", "supplier"]),
                new(
                    IntentId: IntentOutstandingPayables,
                    Description: "Total unpaid accounts payable and open supplier bills.",
                    RequiredPermission: PurchasingPermissions.BillsRead,
                    Synonyms: ["outstanding payables", "accounts payable", "unpaid bills", "AP balance", "supplier balances"],
                    ExampleQuestions:
                    [
                        "What is our total accounts payable?",
                        "Show unpaid supplier bills",
                        "Which bills are overdue?"
                    ],
                    AllowedFilters: ["supplier", "overdueOnly"],
                    AllowedGroupByFields: [])
            ],
            BusinessRules:
            [
                "Pending purchase orders include Draft, Submitted, and PartiallyReceived statuses.",
                "Posted, PartiallyPaid, Paid, and Overdue bills count toward recognized purchases.",
                "Outstanding payables include Posted, PartiallyPaid, and Overdue bills with OutstandingAmount > 0."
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
            IntentPendingPurchaseOrders => ExecutePendingPurchaseOrdersAsync(plan, context, cancellationToken),
            IntentPurchasesSummary => ExecutePurchasesSummaryAsync(plan, context, cancellationToken),
            IntentOutstandingPayables => ExecuteOutstandingPayablesAsync(plan, context, cancellationToken),
            _ => throw new InvalidOperationException($"Unsupported purchasing AI intent '{plan.Intent}'.")
        };
    }

    private async Task<AiResponseData> ExecutePendingPurchaseOrdersAsync(
        QueryPlan plan,
        AssistantContext context,
        CancellationToken cancellationToken)
    {
        var supplierFilter = GetFilterValue(plan, "supplier", "supplierName");
        var statusFilter = GetFilterValue(plan, "status");

        var orders = await _dbContext.PurchaseOrders
            .AsNoTracking()
            .Where(o => o.Status == PurchaseOrderStatus.Draft
                || o.Status == PurchaseOrderStatus.Submitted
                || o.Status == PurchaseOrderStatus.PartiallyReceived)
            .Select(o => new
            {
                o.Id,
                o.OrderNumber,
                o.SupplierName,
                o.Status,
                o.OrderDate,
                o.ExpectedDate,
                o.GrandTotal,
                o.CurrencyCode
            })
            .ToListAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(supplierFilter))
        {
            orders = orders
                .Where(o => o.SupplierName.Contains(supplierFilter, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        if (!string.IsNullOrWhiteSpace(statusFilter)
            && Enum.TryParse<PurchaseOrderStatus>(statusFilter, ignoreCase: true, out var parsedStatus))
        {
            orders = orders.Where(o => o.Status == parsedStatus).ToList();
        }

        var currency = orders.FirstOrDefault(o => !string.IsNullOrWhiteSpace(o.CurrencyCode))?.CurrencyCode
            ?? context.CurrencyCode;
        var totalValue = orders.Sum(o => o.GrandTotal);
        var limit = ResolveLimit(plan.Limit, context.MaxRows);

        var pageItems = orders
            .OrderByDescending(o => o.OrderDate)
            .ThenBy(o => o.OrderNumber, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .ToList();

        var rows = pageItems
            .Select(o => (IReadOnlyList<string>)
            [
                o.OrderNumber,
                o.SupplierName,
                o.Status.ToString(),
                o.OrderDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                o.ExpectedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "-",
                FormatMoney(o.GrandTotal, o.CurrencyCode)
            ])
            .ToList();

        var rowLinks = pageItems
            .Select(o => (string?)$"/purchasing/orders/{o.Id}")
            .ToList();

        var summary = orders.Count == 0
            ? "No pending purchase orders found."
            : $"Found {orders.Count} pending purchase order(s) totaling {FormatMoney(totalValue, currency)}.";

        return new AiResponseData(
            Type: AiResponseType.Table,
            Summary: summary,
            Metric: new AiMetricData("Pending Purchase Orders", orders.Count.ToString(CultureInfo.InvariantCulture), FormatMoney(totalValue, currency)),
            Table: new AiTableData(["Order #", "Supplier", "Status", "Order Date", "Expected Date", "Grand Total"], rows, orders.Count, rowLinks));
    }

    private async Task<AiResponseData> ExecutePurchasesSummaryAsync(
        QueryPlan plan,
        AssistantContext context,
        CancellationToken cancellationToken)
    {
        var (fromDate, toDate) = ResolveDateRange(plan, context.TodayUtc);
        var supplierFilter = GetFilterValue(plan, "supplier", "supplierName");

        var bills = await _dbContext.PurchaseBills
            .AsNoTracking()
            .Where(b => b.BillDate >= fromDate && b.BillDate <= toDate)
            .Where(b => b.Status == PurchaseBillStatus.Posted
                || b.Status == PurchaseBillStatus.PartiallyPaid
                || b.Status == PurchaseBillStatus.Paid
                || b.Status == PurchaseBillStatus.Overdue)
            .Select(b => new
            {
                b.SupplierName,
                b.BillDate,
                b.GrandTotal,
                b.CurrencyCode
            })
            .ToListAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(supplierFilter))
        {
            bills = bills
                .Where(b => b.SupplierName.Contains(supplierFilter, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        var currency = bills.FirstOrDefault(b => !string.IsNullOrWhiteSpace(b.CurrencyCode))?.CurrencyCode
            ?? context.CurrencyCode;
        var totalPurchases = bills.Sum(b => b.GrandTotal);
        var limit = ResolveLimit(plan.Limit, context.MaxRows);

        if (string.Equals(plan.GroupBy, "month", StringComparison.OrdinalIgnoreCase))
        {
            var points = bills
                .GroupBy(b => new { b.BillDate.Year, b.BillDate.Month })
                .OrderBy(g => g.Key.Year)
                .ThenBy(g => g.Key.Month)
                .Take(limit)
                .Select(g => new AiChartPoint($"{g.Key.Year:D4}-{g.Key.Month:D2}", g.Sum(x => x.GrandTotal)))
                .ToList();

            return new AiResponseData(
                Type: AiResponseType.Chart,
                Summary: $"Total purchases from {fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd}: {FormatMoney(totalPurchases, currency)} across {bills.Count} bill(s).",
                Metric: new AiMetricData("Total Purchases", FormatMoney(totalPurchases, currency), $"{bills.Count} bill(s)", currency),
                Chart: new AiChartData("Purchases by Month", currency, points));
        }

        if (string.Equals(plan.GroupBy, "supplier", StringComparison.OrdinalIgnoreCase))
        {
            var points = bills
                .GroupBy(b => b.SupplierName)
                .Select(g => new AiChartPoint(g.Key, g.Sum(x => x.GrandTotal)))
                .OrderByDescending(p => p.Value)
                .Take(limit)
                .ToList();

            return new AiResponseData(
                Type: AiResponseType.Chart,
                Summary: $"Total purchases from {fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd}: {FormatMoney(totalPurchases, currency)} across {bills.Count} bill(s).",
                Metric: new AiMetricData("Total Purchases", FormatMoney(totalPurchases, currency), $"{bills.Count} bill(s)", currency),
                Chart: new AiChartData("Purchases by Supplier", currency, points));
        }

        return new AiResponseData(
            Type: AiResponseType.Metric,
            Summary: $"Total purchases from {fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd} are {FormatMoney(totalPurchases, currency)} across {bills.Count} bill(s).",
            Metric: new AiMetricData(
                Label: "Total Purchases",
                Value: FormatMoney(totalPurchases, currency),
                Subtext: $"{bills.Count} bill(s) ({fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd})",
                Unit: currency));
    }

    private async Task<AiResponseData> ExecuteOutstandingPayablesAsync(
        QueryPlan plan,
        AssistantContext context,
        CancellationToken cancellationToken)
    {
        var supplierFilter = GetFilterValue(plan, "supplier", "supplierName");
        var overdueOnly = string.Equals(GetFilterValue(plan, "overdueOnly", "overdue"), "true", StringComparison.OrdinalIgnoreCase);

        var bills = await _dbContext.PurchaseBills
            .AsNoTracking()
            .Where(b => b.Status == PurchaseBillStatus.Posted
                || b.Status == PurchaseBillStatus.PartiallyPaid
                || b.Status == PurchaseBillStatus.Overdue)
            .Select(b => new
            {
                b.Id,
                b.BillNumber,
                b.SupplierName,
                b.DueDate,
                b.GrandTotal,
                b.OutstandingAmount,
                b.Status,
                b.CurrencyCode
            })
            .ToListAsync(cancellationToken);

        bills = bills.Where(b => b.OutstandingAmount > 0m).ToList();

        if (!string.IsNullOrWhiteSpace(supplierFilter))
        {
            bills = bills
                .Where(b => b.SupplierName.Contains(supplierFilter, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        if (overdueOnly)
        {
            bills = bills
                .Where(b => b.Status == PurchaseBillStatus.Overdue || b.DueDate < context.TodayUtc)
                .ToList();
        }

        var currency = bills.FirstOrDefault(b => !string.IsNullOrWhiteSpace(b.CurrencyCode))?.CurrencyCode
            ?? context.CurrencyCode;
        var totalOutstanding = bills.Sum(b => b.OutstandingAmount);
        var limit = ResolveLimit(plan.Limit, context.MaxRows);

        var pageItems = bills
            .OrderByDescending(b => b.OutstandingAmount)
            .ThenBy(b => b.DueDate)
            .Take(limit)
            .ToList();

        var rows = pageItems
            .Select(b => (IReadOnlyList<string>)
            [
                b.BillNumber,
                b.SupplierName,
                b.DueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                FormatMoney(b.GrandTotal, b.CurrencyCode),
                FormatMoney(b.OutstandingAmount, b.CurrencyCode),
                b.DueDate < context.TodayUtc ? "Overdue" : b.Status.ToString()
            ])
            .ToList();

        var rowLinks = pageItems
            .Select(b => (string?)$"/purchasing/bills/{b.Id}")
            .ToList();

        var summary = bills.Count == 0
            ? "No outstanding accounts payable found."
            : $"Total outstanding payables: {FormatMoney(totalOutstanding, currency)} across {bills.Count} open bill(s).";

        return new AiResponseData(
            Type: AiResponseType.Table,
            Summary: summary,
            Metric: new AiMetricData("Outstanding Payables", FormatMoney(totalOutstanding, currency), $"{bills.Count} open bill(s)", currency),
            Table: new AiTableData(["Bill #", "Supplier", "Due Date", "Total", "Outstanding", "Status"], rows, bills.Count, rowLinks));
    }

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
