using System.Globalization;
using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.AI;
using OpenFlowErp.Modules.Catalog.Persistence;

namespace OpenFlowErp.Modules.Catalog.AI;

internal sealed class CatalogAiIntegration : IAiModuleMetadataProvider, IModuleQueryHandler
{
    public const string IntentProductLookup = "catalog_product_lookup";
    public const string IntentInactiveProducts = "catalog_inactive_products";

    private static readonly HashSet<string> SupportedIntentIds = new(StringComparer.OrdinalIgnoreCase)
    {
        IntentProductLookup,
        IntentInactiveProducts
    };

    private readonly CatalogDbContext _dbContext;

    public CatalogAiIntegration(CatalogDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public string ModuleId => CatalogPermissions.ModuleName;

    public bool CanHandle(string intent) =>
        !string.IsNullOrWhiteSpace(intent) && SupportedIntentIds.Contains(intent.Trim());

    public ModuleMetadata GetMetadata() =>
        new(
            ModuleId: CatalogPermissions.ModuleName,
            ModuleName: "Product Catalog",
            IsEnabled: true,
            Description: "Products, SKUs, product categories, and units of measure.",
            BusinessTerms:
            [
                "catalog",
                "products",
                "sku",
                "items",
                "categories",
                "units of measure",
                "inactive products",
                "discontinued products"
            ],
            Entities:
            [
                new(
                    Name: "Product",
                    Description: "Catalog product master records with SKU, name, category, unit of measure, and active status.",
                    QueryableFields: ["Sku", "Name", "Description", "CategoryId", "UnitOfMeasureId", "IsActive"],
                    Relationships: ["ProductCategory", "UnitOfMeasure"]),
                new(
                    Name: "ProductCategory",
                    Description: "Hierarchical product categories.",
                    QueryableFields: ["Name", "Description", "IsActive"],
                    Relationships: ["Product"]),
                new(
                    Name: "UnitOfMeasure",
                    Description: "Units of measure with abbreviation and decimal precision.",
                    QueryableFields: ["Name", "Abbreviation", "Precision", "IsActive"],
                    Relationships: ["Product"])
            ],
            SupportedIntents:
            [
                new(
                    IntentId: IntentProductLookup,
                    Description: "Search active catalog products by keyword, SKU, or category, or list active products.",
                    RequiredPermission: CatalogPermissions.ProductsRead,
                    Synonyms: ["product lookup", "find product", "search products", "catalog products", "list products", "sku lookup"],
                    ExampleQuestions:
                    [
                        "Show active products in the catalog",
                        "Find products matching SKU-100",
                        "List products in category Electronics"
                    ],
                    AllowedFilters: ["search", "sku", "category"],
                    AllowedGroupByFields: []),
                new(
                    IntentId: IntentInactiveProducts,
                    Description: "List inactive or deactivated products in the catalog.",
                    RequiredPermission: CatalogPermissions.ProductsRead,
                    Synonyms: ["inactive products", "deactivated products", "disabled products", "archived products"],
                    ExampleQuestions:
                    [
                        "Which products are inactive?",
                        "Show deactivated catalog products"
                    ],
                    AllowedFilters: ["search", "category"],
                    AllowedGroupByFields: [])
            ],
            BusinessRules:
            [
                "Product SKUs are normalized to uppercase.",
                "Inactive products (IsActive = false) are excluded from active product lookups unless specifically queried."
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
            IntentProductLookup => ExecuteProductLookupAsync(plan, context, cancellationToken),
            IntentInactiveProducts => ExecuteInactiveProductsAsync(plan, context, cancellationToken),
            _ => throw new InvalidOperationException($"Unsupported catalog AI intent '{plan.Intent}'.")
        };
    }

    private async Task<AiResponseData> ExecuteProductLookupAsync(
        QueryPlan plan,
        AssistantContext context,
        CancellationToken cancellationToken)
    {
        var searchFilter = GetFilterValue(plan, "search", "query", "name", "product");
        var skuFilter = GetFilterValue(plan, "sku");
        var categoryFilter = GetFilterValue(plan, "category", "categoryName");

        var products = await LoadProductsAsync(isActive: true, cancellationToken);

        if (!string.IsNullOrWhiteSpace(skuFilter))
        {
            products = products
                .Where(p => p.Sku.Contains(skuFilter, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        if (!string.IsNullOrWhiteSpace(categoryFilter))
        {
            products = products
                .Where(p => p.CategoryName.Contains(categoryFilter, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        if (!string.IsNullOrWhiteSpace(searchFilter))
        {
            products = products
                .Where(p => p.Sku.Contains(searchFilter, StringComparison.OrdinalIgnoreCase)
                    || p.Name.Contains(searchFilter, StringComparison.OrdinalIgnoreCase)
                    || (p.Description is not null && p.Description.Contains(searchFilter, StringComparison.OrdinalIgnoreCase))
                    || p.CategoryName.Contains(searchFilter, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        var limit = ResolveLimit(plan.Limit, context.MaxRows);
        var pageItems = products
            .OrderBy(p => p.Sku, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .ToList();

        var rows = pageItems
            .Select(p => (IReadOnlyList<string>)
            [
                p.Sku,
                p.Name,
                p.CategoryName,
                p.UnitAbbreviation,
                "Active"
            ])
            .ToList();

        var rowLinks = pageItems
            .Select(p => (string?)$"/catalog/products/{p.Id}")
            .ToList();

        var summary = products.Count == 0
            ? "No active catalog products matched your criteria."
            : $"Found {products.Count} active product(s) in the catalog.";

        return new AiResponseData(
            Type: AiResponseType.Table,
            Summary: summary,
            Metric: new AiMetricData("Active Products", products.Count.ToString(CultureInfo.InvariantCulture), $"Showing {pageItems.Count}"),
            Table: new AiTableData(["SKU", "Product", "Category", "Unit", "Status"], rows, products.Count, rowLinks),
            ActionUrl: "/catalog/products",
            ActionLabel: "Open Products");
    }

    private async Task<AiResponseData> ExecuteInactiveProductsAsync(
        QueryPlan plan,
        AssistantContext context,
        CancellationToken cancellationToken)
    {
        var searchFilter = GetFilterValue(plan, "search", "query", "name", "product");
        var categoryFilter = GetFilterValue(plan, "category", "categoryName");

        var products = await LoadProductsAsync(isActive: false, cancellationToken);

        if (!string.IsNullOrWhiteSpace(categoryFilter))
        {
            products = products
                .Where(p => p.CategoryName.Contains(categoryFilter, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        if (!string.IsNullOrWhiteSpace(searchFilter))
        {
            products = products
                .Where(p => p.Sku.Contains(searchFilter, StringComparison.OrdinalIgnoreCase)
                    || p.Name.Contains(searchFilter, StringComparison.OrdinalIgnoreCase)
                    || p.CategoryName.Contains(searchFilter, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        var limit = ResolveLimit(plan.Limit, context.MaxRows);
        var pageItems = products
            .OrderBy(p => p.Sku, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .ToList();

        var rows = pageItems
            .Select(p => (IReadOnlyList<string>)
            [
                p.Sku,
                p.Name,
                p.CategoryName,
                p.UnitAbbreviation,
                "Inactive"
            ])
            .ToList();

        var rowLinks = pageItems
            .Select(p => (string?)$"/catalog/products/{p.Id}")
            .ToList();

        var summary = products.Count == 0
            ? "No inactive products found in the catalog."
            : $"Found {products.Count} inactive product(s) in the catalog.";

        return new AiResponseData(
            Type: AiResponseType.Table,
            Summary: summary,
            Metric: new AiMetricData("Inactive Products", products.Count.ToString(CultureInfo.InvariantCulture), $"Showing {pageItems.Count}"),
            Table: new AiTableData(["SKU", "Product", "Category", "Unit", "Status"], rows, products.Count, rowLinks),
            ActionUrl: "/catalog/products",
            ActionLabel: "Open Products");
    }

    private async Task<List<ProductRow>> LoadProductsAsync(bool isActive, CancellationToken cancellationToken)
    {
        var categories = await _dbContext.Categories
            .AsNoTracking()
            .Select(c => new { c.Id, c.Name })
            .ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);

        var units = await _dbContext.UnitsOfMeasure
            .AsNoTracking()
            .Select(u => new { u.Id, u.Abbreviation })
            .ToDictionaryAsync(u => u.Id, u => u.Abbreviation, cancellationToken);

        var rawProducts = await _dbContext.Products
            .AsNoTracking()
            .Where(p => p.IsActive == isActive)
            .Select(p => new
            {
                p.Id,
                p.Sku,
                p.Name,
                p.Description,
                p.CategoryId,
                p.UnitOfMeasureId
            })
            .ToListAsync(cancellationToken);

        return rawProducts
            .Select(p => new ProductRow(
                p.Id,
                p.Sku,
                p.Name,
                p.Description,
                categories.GetValueOrDefault(p.CategoryId, "-"),
                units.GetValueOrDefault(p.UnitOfMeasureId, "-")))
            .ToList();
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

    private sealed record ProductRow(
        Guid Id,
        string Sku,
        string Name,
        string? Description,
        string CategoryName,
        string UnitAbbreviation);
}
