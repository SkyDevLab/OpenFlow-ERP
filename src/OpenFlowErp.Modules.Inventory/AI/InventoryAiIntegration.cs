using System.Globalization;
using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.AI;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Modules.Catalog.Contracts;
using OpenFlowErp.Modules.Inventory.Persistence;

namespace OpenFlowErp.Modules.Inventory.AI;

internal sealed class InventoryAiIntegration : IAiModuleMetadataProvider, IModuleQueryHandler
{
    public const string IntentStockValue = "inventory_stock_value";
    public const string IntentLowStock = "inventory_low_stock";
    public const string IntentSlowMoving = "inventory_slow_moving";

    private static readonly HashSet<string> SupportedIntentIds = new(StringComparer.OrdinalIgnoreCase)
    {
        IntentStockValue,
        IntentLowStock,
        IntentSlowMoving
    };

    private readonly InventoryDbContext _dbContext;
    private readonly ICatalogQueryService _catalogQueryService;

    public InventoryAiIntegration(
        InventoryDbContext dbContext,
        ICatalogQueryService catalogQueryService)
    {
        _dbContext = dbContext;
        _catalogQueryService = catalogQueryService;
    }

    public string ModuleId => InventoryPermissions.ModuleName;

    public bool CanHandle(string intent) =>
        !string.IsNullOrWhiteSpace(intent) && SupportedIntentIds.Contains(intent.Trim());

    public ModuleMetadata GetMetadata() =>
        new(
            ModuleId: InventoryPermissions.ModuleName,
            ModuleName: "Inventory Management",
            IsEnabled: true,
            Description: "Warehouses, stock balances, stock movements, and perpetual moving-average inventory valuation.",
            BusinessTerms:
            [
                "stock",
                "inventory",
                "warehouse",
                "valuation",
                "low stock",
                "slow moving",
                "dead stock",
                "quantity on hand",
                "moving average cost"
            ],
            Entities:
            [
                new(
                    Name: "StockBalance",
                    Description: "Current quantity on hand per product, warehouse, and storage location.",
                    QueryableFields: ["ProductId", "WarehouseId", "StorageLocationId", "QuantityOnHand"],
                    Relationships: ["Warehouse", "StorageLocation", "Product"]),
                new(
                    Name: "InventoryValuationAccount",
                    Description: "Perpetual Moving Average Cost valuation balance per product and warehouse.",
                    QueryableFields: ["ProductId", "WarehouseId", "QuantityOnHand", "TotalValue", "MovingAverageUnitCost", "CurrencyCode"],
                    Relationships: ["Warehouse", "Product"]),
                new(
                    Name: "StockMovement",
                    Description: "Immutable stock movement ledger entries with timestamps and movement types.",
                    QueryableFields: ["ProductId", "WarehouseId", "MovementType", "Quantity", "OccurredAtUtc"],
                    Relationships: ["Warehouse", "Product"]),
                new(
                    Name: "Warehouse",
                    Description: "Physical or logical warehouses holding inventory.",
                    QueryableFields: ["Code", "Name", "IsActive"],
                    Relationships: ["StockBalance", "StorageLocation"])
            ],
            SupportedIntents:
            [
                new(
                    IntentId: IntentStockValue,
                    Description: "Total inventory valuation and quantity on hand, optionally grouped by warehouse.",
                    RequiredPermission: InventoryPermissions.StockRead,
                    Synonyms: ["stock value", "inventory value", "total stock", "inventory valuation", "stock on hand value"],
                    ExampleQuestions:
                    [
                        "What is our total inventory value?",
                        "Show stock value by warehouse",
                        "How much inventory do we have in warehouse MAIN?"
                    ],
                    AllowedFilters: ["warehouse", "warehouseCode"],
                    AllowedGroupByFields: ["warehouse"]),
                new(
                    IntentId: IntentLowStock,
                    Description: "Products whose quantity on hand is at or below a stock threshold (default 10).",
                    RequiredPermission: InventoryPermissions.StockRead,
                    Synonyms: ["low stock", "reorder", "running low", "out of stock", "shortage"],
                    ExampleQuestions:
                    [
                        "Which products are low on stock?",
                        "Show items with stock below 5",
                        "What products need reordering?"
                    ],
                    AllowedFilters: ["threshold", "warehouse", "warehouseCode"],
                    AllowedGroupByFields: []),
                new(
                    IntentId: IntentSlowMoving,
                    Description: "Stocked products with no stock movements in the last N days (default 90).",
                    RequiredPermission: InventoryPermissions.StockRead,
                    Synonyms: ["slow moving", "dead stock", "stale inventory", "no movement", "aged stock"],
                    ExampleQuestions:
                    [
                        "Which products are slow moving?",
                        "Show items with no stock movement in the last 60 days",
                        "What dead stock do we have?"
                    ],
                    AllowedFilters: ["days", "warehouse", "warehouseCode"],
                    AllowedGroupByFields: [])
            ],
            BusinessRules:
            [
                "Stock quantities cannot be negative.",
                "Inventory valuation uses Moving Average Cost (MAC).",
                "Slow-moving items are stocked products (QuantityOnHand > 0) with no movements in the lookback window."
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
            IntentStockValue => ExecuteStockValueAsync(plan, context, cancellationToken),
            IntentLowStock => ExecuteLowStockAsync(plan, context, cancellationToken),
            IntentSlowMoving => ExecuteSlowMovingAsync(plan, context, cancellationToken),
            _ => throw new InvalidOperationException($"Unsupported inventory AI intent '{plan.Intent}'.")
        };
    }

    private async Task<AiResponseData> ExecuteStockValueAsync(
        QueryPlan plan,
        AssistantContext context,
        CancellationToken cancellationToken)
    {
        var warehouses = await _dbContext.Warehouses
            .AsNoTracking()
            .Select(w => new { w.Id, w.Code, w.Name })
            .ToListAsync(cancellationToken);

        var warehouseFilter = GetFilterValue(plan, "warehouse", "warehouseCode");
        var matchedWarehouseIds = MatchWarehouseIds(warehouses.Select(w => (w.Id, w.Code, w.Name)), warehouseFilter);

        var balances = await _dbContext.StockBalances
            .AsNoTracking()
            .Select(b => new { b.WarehouseId, b.QuantityOnHand })
            .ToListAsync(cancellationToken);

        var valuations = await _dbContext.ValuationAccounts
            .AsNoTracking()
            .Select(v => new { v.WarehouseId, v.QuantityOnHand, v.TotalValue, v.CurrencyCode })
            .ToListAsync(cancellationToken);

        if (matchedWarehouseIds is not null)
        {
            balances = balances.Where(b => matchedWarehouseIds.Contains(b.WarehouseId)).ToList();
            valuations = valuations.Where(v => matchedWarehouseIds.Contains(v.WarehouseId)).ToList();
        }

        var currency = valuations.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v.CurrencyCode))?.CurrencyCode
            ?? context.CurrencyCode;

        var totalValue = valuations.Sum(v => v.TotalValue);
        var totalQty = balances.Count > 0
            ? balances.Sum(b => b.QuantityOnHand)
            : valuations.Sum(v => v.QuantityOnHand);

        if (string.Equals(plan.GroupBy, "warehouse", StringComparison.OrdinalIgnoreCase))
        {
            var limit = ResolveLimit(plan.Limit, context.MaxRows);
            var qtyByWh = balances
                .GroupBy(b => b.WarehouseId)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.QuantityOnHand));
            var valByWh = valuations
                .GroupBy(v => v.WarehouseId)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.TotalValue));

            var whRows = warehouses
                .Where(w => matchedWarehouseIds is null || matchedWarehouseIds.Contains(w.Id))
                .Select(w => new
                {
                    w.Code,
                    w.Name,
                    Quantity = qtyByWh.GetValueOrDefault(w.Id, 0m),
                    Value = valByWh.GetValueOrDefault(w.Id, 0m)
                })
                .OrderByDescending(x => x.Value)
                .ThenBy(x => x.Code, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var rows = whRows
                .Take(limit)
                .Select(x => (IReadOnlyList<string>)
                [
                    x.Code,
                    x.Name,
                    FormatQty(x.Quantity),
                    FormatMoney(x.Value, currency)
                ])
                .ToList();

            return new AiResponseData(
                Type: AiResponseType.Table,
                Summary: $"Inventory value across {whRows.Count} warehouse(s): {FormatMoney(totalValue, currency)} ({FormatQty(totalQty)} units total).",
                Metric: new AiMetricData("Total Inventory Value", FormatMoney(totalValue, currency), $"{FormatQty(totalQty)} units", currency),
                Table: new AiTableData(["Warehouse Code", "Warehouse Name", "Quantity On Hand", "Total Value"], rows, whRows.Count),
                ActionUrl: "/inventory/dashboard",
                ActionLabel: "Open Inventory Dashboard");
        }

        var activeWarehouseCount = balances.Select(b => b.WarehouseId)
            .Concat(valuations.Select(v => v.WarehouseId))
            .Distinct()
            .Count();

        return new AiResponseData(
            Type: AiResponseType.Metric,
            Summary: $"Total inventory value is {FormatMoney(totalValue, currency)} across {FormatQty(totalQty)} units in {activeWarehouseCount} warehouse(s).",
            Metric: new AiMetricData(
                Label: "Total Inventory Value",
                Value: FormatMoney(totalValue, currency),
                Subtext: $"{FormatQty(totalQty)} units across {activeWarehouseCount} warehouse(s)",
                Unit: currency),
            ActionUrl: "/inventory/dashboard",
            ActionLabel: "Open Inventory Dashboard");
    }

    private async Task<AiResponseData> ExecuteLowStockAsync(
        QueryPlan plan,
        AssistantContext context,
        CancellationToken cancellationToken)
    {
        var threshold = ParseDecimalFilter(plan, 10m, "threshold", "quantity", "minQuantity");
        if (threshold < 0m)
        {
            threshold = 0m;
        }

        var warehouseFilter = GetFilterValue(plan, "warehouse", "warehouseCode");
        HashSet<Guid>? matchedWarehouseIds = null;
        if (!string.IsNullOrWhiteSpace(warehouseFilter))
        {
            var warehouses = await _dbContext.Warehouses
                .AsNoTracking()
                .Select(w => new { w.Id, w.Code, w.Name })
                .ToListAsync(cancellationToken);
            matchedWarehouseIds = MatchWarehouseIds(warehouses.Select(w => (w.Id, w.Code, w.Name)), warehouseFilter);
        }

        var balances = await _dbContext.StockBalances
            .AsNoTracking()
            .Select(b => new { b.ProductId, b.WarehouseId, b.QuantityOnHand })
            .ToListAsync(cancellationToken);

        if (matchedWarehouseIds is not null)
        {
            balances = balances.Where(b => matchedWarehouseIds.Contains(b.WarehouseId)).ToList();
        }

        var lowStockProducts = balances
            .GroupBy(b => b.ProductId)
            .Select(g => new { ProductId = g.Key, QuantityOnHand = g.Sum(x => x.QuantityOnHand) })
            .Where(x => x.QuantityOnHand <= threshold)
            .OrderBy(x => x.QuantityOnHand)
            .ToList();

        var limit = ResolveLimit(plan.Limit, context.MaxRows);
        var pageItems = lowStockProducts.Take(limit).ToList();

        var productLookup = pageItems.Count == 0
            ? new Dictionary<Guid, CatalogProductSummaryDto>()
            : await _catalogQueryService.GetProductsByIdsAsync(
                pageItems.Select(x => x.ProductId).ToList(),
                cancellationToken);

        var rows = pageItems
            .Select(item =>
            {
                productLookup.TryGetValue(item.ProductId, out var product);
                return (IReadOnlyList<string>)
                [
                    product?.Sku ?? item.ProductId.ToString()[..8],
                    product?.Name ?? "Unknown Product",
                    FormatQty(item.QuantityOnHand),
                    product?.UnitAbbreviation ?? "-",
                    FormatQty(threshold)
                ];
            })
            .ToList();

        var rowLinks = pageItems
            .Select(item => (string?)$"/inventory/products/{item.ProductId}")
            .ToList();

        var summary = lowStockProducts.Count == 0
            ? $"No products found with stock at or below {FormatQty(threshold)}."
            : $"Found {lowStockProducts.Count} product(s) with stock at or below {FormatQty(threshold)}.";

        return new AiResponseData(
            Type: AiResponseType.Table,
            Summary: summary,
            Table: new AiTableData(["SKU", "Product", "Quantity On Hand", "Unit", "Threshold"], rows, lowStockProducts.Count, rowLinks));
    }

    private async Task<AiResponseData> ExecuteSlowMovingAsync(
        QueryPlan plan,
        AssistantContext context,
        CancellationToken cancellationToken)
    {
        var days = ParseIntFilter(plan, 90, 1, 3650, "days", "lookbackDays");
        var cutoffUtc = new DateTimeOffset(
            context.TodayUtc.AddDays(-days).ToDateTime(TimeOnly.MinValue),
            TimeSpan.Zero);

        var warehouseFilter = GetFilterValue(plan, "warehouse", "warehouseCode");
        HashSet<Guid>? matchedWarehouseIds = null;
        if (!string.IsNullOrWhiteSpace(warehouseFilter))
        {
            var warehouses = await _dbContext.Warehouses
                .AsNoTracking()
                .Select(w => new { w.Id, w.Code, w.Name })
                .ToListAsync(cancellationToken);
            matchedWarehouseIds = MatchWarehouseIds(warehouses.Select(w => (w.Id, w.Code, w.Name)), warehouseFilter);
        }

        var balances = await _dbContext.StockBalances
            .AsNoTracking()
            .Select(b => new { b.ProductId, b.WarehouseId, b.QuantityOnHand })
            .ToListAsync(cancellationToken);

        if (matchedWarehouseIds is not null)
        {
            balances = balances.Where(b => matchedWarehouseIds.Contains(b.WarehouseId)).ToList();
        }

        var stockedProducts = balances
            .GroupBy(b => b.ProductId)
            .Select(g => new { ProductId = g.Key, QuantityOnHand = g.Sum(x => x.QuantityOnHand) })
            .Where(x => x.QuantityOnHand > 0m)
            .ToList();

        List<(Guid ProductId, DateTimeOffset OccurredAtUtc)> allMovements;
        if (_dbContext.Provider == DatabaseProvider.PostgreSQL)
        {
            var query = _dbContext.StockMovements
                .AsNoTracking()
                .Where(m => m.OccurredAtUtc >= cutoffUtc);
            if (matchedWarehouseIds is not null)
            {
                query = query.Where(m => matchedWarehouseIds.Contains(m.WarehouseId));
            }

            var recent = await query
                .Select(m => new { m.ProductId, m.OccurredAtUtc })
                .ToListAsync(cancellationToken);
            allMovements = recent.Select(m => (m.ProductId, m.OccurredAtUtc)).ToList();
        }
        else
        {
            var raw = await _dbContext.StockMovements
                .AsNoTracking()
                .Select(m => new { m.ProductId, m.WarehouseId, m.OccurredAtUtc })
                .ToListAsync(cancellationToken);

            allMovements = raw
                .Where(m => (matchedWarehouseIds is null || matchedWarehouseIds.Contains(m.WarehouseId))
                    && m.OccurredAtUtc >= cutoffUtc)
                .Select(m => (m.ProductId, m.OccurredAtUtc))
                .ToList();
        }

        var activeProductIds = allMovements.Select(m => m.ProductId).ToHashSet();
        var slowMoving = stockedProducts
            .Where(p => !activeProductIds.Contains(p.ProductId))
            .OrderByDescending(p => p.QuantityOnHand)
            .ToList();

        var limit = ResolveLimit(plan.Limit, context.MaxRows);
        var pageItems = slowMoving.Take(limit).ToList();

        var productLookup = pageItems.Count == 0
            ? new Dictionary<Guid, CatalogProductSummaryDto>()
            : await _catalogQueryService.GetProductsByIdsAsync(
                pageItems.Select(x => x.ProductId).ToList(),
                cancellationToken);

        var rows = pageItems
            .Select(item =>
            {
                productLookup.TryGetValue(item.ProductId, out var product);
                return (IReadOnlyList<string>)
                [
                    product?.Sku ?? item.ProductId.ToString()[..8],
                    product?.Name ?? "Unknown Product",
                    FormatQty(item.QuantityOnHand),
                    product?.UnitAbbreviation ?? "-",
                    $"{days} days"
                ];
            })
            .ToList();

        var rowLinks = pageItems
            .Select(item => (string?)$"/inventory/products/{item.ProductId}")
            .ToList();

        var summary = slowMoving.Count == 0
            ? $"No slow-moving stocked products found without movements in the last {days} days."
            : $"Found {slowMoving.Count} stocked product(s) with no movements in the last {days} days.";

        return new AiResponseData(
            Type: AiResponseType.Table,
            Summary: summary,
            Table: new AiTableData(["SKU", "Product", "Quantity On Hand", "Unit", "No Movement Window"], rows, slowMoving.Count, rowLinks));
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

    private static decimal ParseDecimalFilter(QueryPlan plan, decimal defaultValue, params string[] fieldNames)
    {
        var raw = GetFilterValue(plan, fieldNames);
        return raw is not null && decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : defaultValue;
    }

    private static int ParseIntFilter(QueryPlan plan, int defaultValue, int min, int max, params string[] fieldNames)
    {
        var raw = GetFilterValue(plan, fieldNames);
        return raw is not null && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? Math.Clamp(parsed, min, max)
            : defaultValue;
    }

    private static HashSet<Guid>? MatchWarehouseIds(
        IEnumerable<(Guid Id, string Code, string Name)> warehouses,
        string? filter)
    {
        if (string.IsNullOrWhiteSpace(filter))
        {
            return null;
        }

        var trimmed = filter.Trim();
        return warehouses
            .Where(w => string.Equals(w.Code, trimmed, StringComparison.OrdinalIgnoreCase)
                || w.Name.Contains(trimmed, StringComparison.OrdinalIgnoreCase))
            .Select(w => w.Id)
            .ToHashSet();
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

    private static string FormatQty(decimal qty) =>
        string.Format(CultureInfo.InvariantCulture, "{0:N2}", qty);
}
