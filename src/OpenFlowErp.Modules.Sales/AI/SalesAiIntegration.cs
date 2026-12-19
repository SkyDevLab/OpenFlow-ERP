using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenFlowErp.Core.AI;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Sales.Domain;
using OpenFlowErp.Modules.Sales.Persistence;

namespace OpenFlowErp.Modules.Sales.AI;

internal sealed class SalesAiIntegration : IAiModuleMetadataProvider, IModuleQueryHandler
{
    public const string IntentSalesSummary = "sales_summary";
    public const string IntentTopCustomers = "top_customers";
    public const string IntentTopProducts = "top_products";
    public const string IntentOutstandingReceivables = "outstanding_receivables";

    private static readonly HashSet<string> SupportedIntentIds = new(StringComparer.OrdinalIgnoreCase)
    {
        IntentSalesSummary,
        IntentTopCustomers,
        IntentTopProducts,
        IntentOutstandingReceivables
    };

    private readonly IServiceProvider _serviceProvider;
    private readonly bool _isEnabled;

    public SalesAiIntegration(IServiceProvider serviceProvider, IOptions<DatabaseOptions> databaseOptions)
    {
        _serviceProvider = serviceProvider;
        _isEnabled = databaseOptions.Value.Provider == DatabaseProvider.PostgreSQL;
    }

    private SalesDbContext _dbContext => _serviceProvider.GetRequiredService<SalesDbContext>();

    public string ModuleId => SalesPermissions.ModuleName;

    public bool CanHandle(string intent) =>
        !string.IsNullOrWhiteSpace(intent) && SupportedIntentIds.Contains(intent.Trim());

    public ModuleMetadata GetMetadata() =>
        new(
            ModuleId: SalesPermissions.ModuleName,
            ModuleName: "Sales",
            IsEnabled: _isEnabled,
            Description: "Customers, quotations, sales orders, deliveries, sales invoices, and accounts receivable.",
            BusinessTerms:
            [
                "sales",
                "revenue",
                "invoices",
                "customers",
                "accounts receivable",
                "receivables",
                "unpaid invoices",
                "top customers"
            ],
            Entities:
            [
                new(
                    Name: "SalesInvoice",
                    Description: "Customer sales invoices tracking grand total, paid amount, and outstanding balance.",
                    QueryableFields: ["InvoiceNumber", "CustomerNameSnapshot", "InvoiceDate", "DueDate", "Status", "GrandTotal", "OutstandingAmount", "CurrencyCode"],
                    Relationships: ["Customer", "SalesOrder"]),
                new(
                    Name: "Customer",
                    Description: "Customer master records.",
                    QueryableFields: ["Code", "Name", "IsActive", "PaymentTermsDays"],
                    Relationships: ["SalesInvoice", "SalesOrder"])
            ],
            SupportedIntents:
            [
                new(
                    IntentId: IntentSalesSummary,
                    Description: "Total sales revenue and invoice count for a period, optionally grouped by month or customer.",
                    RequiredPermission: SalesPermissions.InvoicesRead,
                    Synonyms: ["sales summary", "total sales", "revenue", "sales this month", "sales last month"],
                    ExampleQuestions:
                    [
                        "What were our total sales last month?",
                        "Show sales revenue this quarter",
                        "Show monthly sales revenue this year"
                    ],
                    AllowedFilters: ["customer"],
                    AllowedGroupByFields: ["month", "customer"]),
                new(
                    IntentId: IntentTopCustomers,
                    Description: "Top customers ranked by total invoiced sales.",
                    RequiredPermission: SalesPermissions.InvoicesRead,
                    Synonyms: ["top customers", "best customers", "biggest customers", "highest revenue customers"],
                    ExampleQuestions:
                    [
                        "Who are our top 5 customers?",
                        "Show top customers this quarter",
                        "Who bought the most from us?"
                    ],
                    AllowedFilters: [],
                    AllowedGroupByFields: []),
                new(
                    IntentId: IntentTopProducts,
                    Description: "Most sold and highest-revenue products ranked by invoiced quantity and sales revenue.",
                    RequiredPermission: SalesPermissions.InvoicesRead,
                    Synonyms:
                    [
                        "top products",
                        "most sold product",
                        "most sold",
                        "best selling",
                        "top selling",
                        "highest revenue product",
                        "most profitable product",
                        "best product",
                        "product sales"
                    ],
                    ExampleQuestions:
                    [
                        "Which is our most sold product?",
                        "Which products generate the most revenue?",
                        "Show top 5 selling products"
                    ],
                    AllowedFilters: ["period"],
                    AllowedGroupByFields: []),
                new(
                    IntentId: IntentOutstandingReceivables,
                    Description: "Total unpaid accounts receivable and open customer invoices.",
                    RequiredPermission: SalesPermissions.InvoicesRead,
                    Synonyms: ["outstanding receivables", "accounts receivable", "unpaid invoices", "overdue invoices", "AR balance"],
                    ExampleQuestions:
                    [
                        "What is our total accounts receivable?",
                        "Show unpaid customer invoices",
                        "Which customer invoices are overdue?"
                    ],
                    AllowedFilters: ["customer", "overdueOnly"],
                    AllowedGroupByFields: [])
            ],
            BusinessRules:
            [
                "Only posted, partially paid, paid, and overdue invoices count toward recognized sales revenue.",
                "Outstanding receivables include posted, partially paid, and overdue invoices with OutstandingAmount > 0."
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
            IntentSalesSummary => ExecuteSalesSummaryAsync(plan, context, cancellationToken),
            IntentTopCustomers => ExecuteTopCustomersAsync(plan, context, cancellationToken),
            IntentTopProducts => ExecuteTopProductsAsync(plan, context, cancellationToken),
            IntentOutstandingReceivables => ExecuteOutstandingReceivablesAsync(plan, context, cancellationToken),
            _ => throw new InvalidOperationException($"Unsupported sales AI intent '{plan.Intent}'.")
        };
    }

    private async Task<AiResponseData> ExecuteSalesSummaryAsync(
        QueryPlan plan,
        AssistantContext context,
        CancellationToken cancellationToken)
    {
        var (fromDate, toDate) = ResolveDateRange(plan, context.TodayUtc);
        var customerFilter = GetFilterValue(plan, "customer", "customerName");

        var invoices = await _dbContext.SalesInvoices
            .AsNoTracking()
            .Where(i => i.InvoiceDate >= fromDate && i.InvoiceDate <= toDate)
            .Where(i => i.Status == SalesInvoiceStatus.Posted
                || i.Status == SalesInvoiceStatus.PartiallyPaid
                || i.Status == SalesInvoiceStatus.Paid
                || i.Status == SalesInvoiceStatus.Overdue)
            .Select(i => new
            {
                i.CustomerNameSnapshot,
                i.InvoiceDate,
                i.GrandTotal,
                i.CurrencyCode
            })
            .ToListAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(customerFilter))
        {
            invoices = invoices
                .Where(i => i.CustomerNameSnapshot.Contains(customerFilter, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        var currency = invoices.FirstOrDefault(i => !string.IsNullOrWhiteSpace(i.CurrencyCode))?.CurrencyCode
            ?? context.CurrencyCode;
        var totalRevenue = invoices.Sum(i => i.GrandTotal);
        var limit = ResolveLimit(plan.Limit, context.MaxRows, defaultLimit: context.MaxRows);

        if (string.Equals(plan.GroupBy, "month", StringComparison.OrdinalIgnoreCase))
        {
            var points = invoices
                .GroupBy(i => new { i.InvoiceDate.Year, i.InvoiceDate.Month })
                .OrderBy(g => g.Key.Year)
                .ThenBy(g => g.Key.Month)
                .Take(limit)
                .Select(g => new AiChartPoint($"{g.Key.Year:D4}-{g.Key.Month:D2}", g.Sum(x => x.GrandTotal)))
                .ToList();

            return new AiResponseData(
                Type: AiResponseType.Chart,
                Summary: $"Total sales from {fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd}: {FormatMoney(totalRevenue, currency)} across {invoices.Count} invoice(s).",
                Metric: new AiMetricData("Total Sales Revenue", FormatMoney(totalRevenue, currency), $"{invoices.Count} invoice(s)", currency),
                Chart: new AiChartData("Sales Revenue by Month", currency, points));
        }

        if (string.Equals(plan.GroupBy, "customer", StringComparison.OrdinalIgnoreCase))
        {
            var points = invoices
                .GroupBy(i => i.CustomerNameSnapshot)
                .Select(g => new AiChartPoint(g.Key, g.Sum(x => x.GrandTotal)))
                .OrderByDescending(p => p.Value)
                .Take(limit)
                .ToList();

            return new AiResponseData(
                Type: AiResponseType.Chart,
                Summary: $"Total sales from {fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd}: {FormatMoney(totalRevenue, currency)} across {invoices.Count} invoice(s).",
                Metric: new AiMetricData("Total Sales Revenue", FormatMoney(totalRevenue, currency), $"{invoices.Count} invoice(s)", currency),
                Chart: new AiChartData("Sales Revenue by Customer", currency, points));
        }

        return new AiResponseData(
            Type: AiResponseType.Metric,
            Summary: $"Total sales revenue from {fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd} is {FormatMoney(totalRevenue, currency)} across {invoices.Count} invoice(s).",
            Metric: new AiMetricData(
                Label: "Total Sales Revenue",
                Value: FormatMoney(totalRevenue, currency),
                Subtext: $"{invoices.Count} invoice(s) ({fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd})",
                Unit: currency));
    }

    private async Task<AiResponseData> ExecuteTopCustomersAsync(
        QueryPlan plan,
        AssistantContext context,
        CancellationToken cancellationToken)
    {
        var hasPeriod = plan.FromDate.HasValue || plan.ToDate.HasValue || !string.IsNullOrWhiteSpace(plan.Period);
        var query = _dbContext.SalesInvoices
            .AsNoTracking()
            .Where(i => i.Status == SalesInvoiceStatus.Posted
                || i.Status == SalesInvoiceStatus.PartiallyPaid
                || i.Status == SalesInvoiceStatus.Paid
                || i.Status == SalesInvoiceStatus.Overdue);

        if (hasPeriod)
        {
            var (fromDate, toDate) = ResolveDateRange(plan, context.TodayUtc);
            query = query.Where(i => i.InvoiceDate >= fromDate && i.InvoiceDate <= toDate);
        }

        var invoices = await query
            .Select(i => new
            {
                i.CustomerId,
                i.CustomerNameSnapshot,
                i.GrandTotal,
                i.OutstandingAmount,
                i.CurrencyCode
            })
            .ToListAsync(cancellationToken);

        var currency = invoices.FirstOrDefault(i => !string.IsNullOrWhiteSpace(i.CurrencyCode))?.CurrencyCode
            ?? context.CurrencyCode;

        var grouped = invoices
            .GroupBy(i => new { i.CustomerId, i.CustomerNameSnapshot })
            .Select(g => new
            {
                g.Key.CustomerId,
                Customer = g.Key.CustomerNameSnapshot,
                InvoiceCount = g.Count(),
                TotalInvoiced = g.Sum(x => x.GrandTotal),
                Outstanding = g.Sum(x => x.OutstandingAmount)
            })
            .OrderByDescending(x => x.TotalInvoiced)
            .ToList();

        var limit = ResolveLimit(plan.Limit, context.MaxRows, defaultLimit: Math.Min(10, Math.Max(1, context.MaxRows)));
        var pageItems = grouped.Take(limit).ToList();
        var rows = pageItems
            .Select(x => (IReadOnlyList<string>)
            [
                x.Customer,
                x.InvoiceCount.ToString(CultureInfo.InvariantCulture),
                FormatMoney(x.TotalInvoiced, currency),
                FormatMoney(x.Outstanding, currency)
            ])
            .ToList();

        var rowLinks = pageItems
            .Select(x => (string?)$"/sales/customers/{x.CustomerId}")
            .ToList();

        var summary = grouped.Count == 0
            ? "No posted customer invoices found."
            : $"Top {rows.Count} customer(s) out of {grouped.Count} by invoiced sales.";

        return new AiResponseData(
            Type: AiResponseType.Table,
            Summary: summary,
            Table: new AiTableData(["Customer", "Invoices", "Total Invoiced", "Outstanding"], rows, grouped.Count, rowLinks));
    }

    private async Task<AiResponseData> ExecuteTopProductsAsync(
        QueryPlan plan,
        AssistantContext context,
        CancellationToken cancellationToken)
    {
        var query = _dbContext.SalesInvoices
            .AsNoTracking()
            .Where(i => i.Status == SalesInvoiceStatus.Posted
                || i.Status == SalesInvoiceStatus.PartiallyPaid
                || i.Status == SalesInvoiceStatus.Paid
                || i.Status == SalesInvoiceStatus.Overdue);

        if (plan.FromDate.HasValue && plan.ToDate.HasValue)
        {
            var from = plan.FromDate.Value;
            var to = plan.ToDate.Value;
            query = query.Where(i => i.InvoiceDate >= from && i.InvoiceDate <= to);
        }

        var lines = await query
            .SelectMany(i => i.Lines.Select(l => new
            {
                l.ProductId,
                l.ProductSku,
                l.ProductName,
                l.Quantity,
                l.LineTotal,
                i.CurrencyCode
            }))
            .ToListAsync(cancellationToken);

        var currency = lines.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l.CurrencyCode))?.CurrencyCode
            ?? context.CurrencyCode;

        var grouped = lines
            .GroupBy(l => new { l.ProductId, l.ProductSku, l.ProductName })
            .Select(g => new
            {
                g.Key.ProductId,
                g.Key.ProductSku,
                g.Key.ProductName,
                QuantitySold = g.Sum(x => x.Quantity),
                Revenue = g.Sum(x => x.LineTotal)
            })
            .OrderByDescending(x => x.Revenue)
            .ThenByDescending(x => x.QuantitySold)
            .ToList();

        var limit = ResolveLimit(plan.Limit, context.MaxRows, defaultLimit: Math.Min(10, Math.Max(1, context.MaxRows)));
        var pageItems = grouped.Take(limit).ToList();
        var rows = pageItems
            .Select(x => (IReadOnlyList<string>)
            [
                x.ProductSku,
                x.ProductName,
                x.QuantitySold.ToString("N2", CultureInfo.InvariantCulture),
                FormatMoney(x.Revenue, currency)
            ])
            .ToList();

        var rowLinks = pageItems
            .Select(x => (string?)$"/catalog/products/{x.ProductId}")
            .ToList();

        var top = pageItems.FirstOrDefault();
        var summary = top is null
            ? "No posted product sales found yet."
            : $"Top selling product is {top.ProductName} ({top.ProductSku}) with {top.QuantitySold:N2} units sold and {FormatMoney(top.Revenue, currency)} in invoiced revenue (ranked by sales revenue & quantity).";

        return new AiResponseData(
            Type: AiResponseType.Table,
            Summary: summary,
            Table: new AiTableData(["SKU", "Product", "Qty Sold", "Sales Revenue"], rows, grouped.Count, rowLinks),
            ActionUrl: "/sales/invoices",
            ActionLabel: "View Sales Invoices");
    }

    private async Task<AiResponseData> ExecuteOutstandingReceivablesAsync(
        QueryPlan plan,
        AssistantContext context,
        CancellationToken cancellationToken)
    {
        var customerFilter = GetFilterValue(plan, "customer", "customerName");
        var overdueOnly = string.Equals(GetFilterValue(plan, "overdueOnly", "overdue"), "true", StringComparison.OrdinalIgnoreCase);

        var invoices = await _dbContext.SalesInvoices
            .AsNoTracking()
            .Where(i => i.Status == SalesInvoiceStatus.Posted
                || i.Status == SalesInvoiceStatus.PartiallyPaid
                || i.Status == SalesInvoiceStatus.Overdue)
            .Select(i => new
            {
                i.Id,
                i.InvoiceNumber,
                i.CustomerNameSnapshot,
                i.DueDate,
                i.GrandTotal,
                i.OutstandingAmount,
                i.Status,
                i.CurrencyCode
            })
            .ToListAsync(cancellationToken);

        invoices = invoices.Where(i => i.OutstandingAmount > 0m).ToList();

        if (!string.IsNullOrWhiteSpace(customerFilter))
        {
            invoices = invoices
                .Where(i => i.CustomerNameSnapshot.Contains(customerFilter, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        if (overdueOnly)
        {
            invoices = invoices
                .Where(i => i.Status == SalesInvoiceStatus.Overdue || i.DueDate < context.TodayUtc)
                .ToList();
        }

        var currency = invoices.FirstOrDefault(i => !string.IsNullOrWhiteSpace(i.CurrencyCode))?.CurrencyCode
            ?? context.CurrencyCode;
        var totalOutstanding = invoices.Sum(i => i.OutstandingAmount);

        var limit = ResolveLimit(plan.Limit, context.MaxRows, defaultLimit: context.MaxRows);
        var pageItems = invoices
            .OrderByDescending(i => i.OutstandingAmount)
            .ThenBy(i => i.DueDate)
            .Take(limit)
            .ToList();

        var rows = pageItems
            .Select(i => (IReadOnlyList<string>)
            [
                i.InvoiceNumber,
                i.CustomerNameSnapshot,
                i.DueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                FormatMoney(i.GrandTotal, currency),
                FormatMoney(i.OutstandingAmount, currency),
                i.DueDate < context.TodayUtc ? "Overdue" : i.Status.ToString()
            ])
            .ToList();

        var rowLinks = pageItems
            .Select(i => (string?)$"/sales/invoices/{i.Id}")
            .ToList();

        var summary = invoices.Count == 0
            ? "No outstanding accounts receivable found."
            : $"Total outstanding receivables: {FormatMoney(totalOutstanding, currency)} across {invoices.Count} open invoice(s).";

        return new AiResponseData(
            Type: AiResponseType.Table,
            Summary: summary,
            Metric: new AiMetricData("Outstanding Receivables", FormatMoney(totalOutstanding, currency), $"{invoices.Count} open invoice(s)", currency),
            Table: new AiTableData(["Invoice #", "Customer", "Due Date", "Total", "Outstanding", "Status"], rows, invoices.Count, rowLinks));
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

    private static int ResolveLimit(int? requestedLimit, int maxRows, int defaultLimit)
    {
        var clampedMax = Math.Max(1, maxRows);
        return requestedLimit.HasValue
            ? Math.Clamp(requestedLimit.Value, 1, clampedMax)
            : Math.Clamp(defaultLimit, 1, clampedMax);
    }

    private static string FormatMoney(decimal amount, string currencyCode) =>
        string.Format(CultureInfo.InvariantCulture, "{0:N2} {1}", amount, currencyCode);
}
