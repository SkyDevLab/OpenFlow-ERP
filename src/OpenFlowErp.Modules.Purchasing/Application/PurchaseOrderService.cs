using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Modules.Catalog.Contracts;
using OpenFlowErp.Modules.Organization.Contracts;
using OpenFlowErp.Modules.Purchasing.Domain;
using OpenFlowErp.Modules.Purchasing.Persistence;

namespace OpenFlowErp.Modules.Purchasing.Application;

internal sealed class PurchaseOrderService
{
    private readonly PurchasingDbContext _dbContext;
    private readonly ICatalogQueryService _catalogQueryService;
    private readonly IOrganizationQueryService _organizationQueryService;
    private readonly INumberSequenceService _numberSequenceService;
    private readonly TimeProvider _timeProvider;

    public PurchaseOrderService(
        PurchasingDbContext dbContext,
        ICatalogQueryService catalogQueryService,
        IOrganizationQueryService organizationQueryService,
        INumberSequenceService numberSequenceService,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _catalogQueryService = catalogQueryService;
        _organizationQueryService = organizationQueryService;
        _numberSequenceService = numberSequenceService;
        _timeProvider = timeProvider;
    }

    public async Task<PagedResult<PurchaseOrderSummaryDto>> GetOrdersAsync(
        string? search,
        PurchaseOrderStatus? status,
        Guid? supplierId,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var query = _dbContext.PurchaseOrders.AsNoTracking().AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(o => o.Status == status.Value);
        }

        if (supplierId.HasValue)
        {
            query = query.Where(o => o.SupplierId == supplierId.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(o =>
                o.OrderNumber.ToLower().Contains(term) ||
                o.SupplierName.ToLower().Contains(term) ||
                (o.ReferenceNumber != null && o.ReferenceNumber.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(o => o.OrderDate)
            .ThenByDescending(o => o.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(o => new PurchaseOrderSummaryDto(
                o.Id,
                o.OrderNumber,
                o.SupplierId,
                o.SupplierName,
                o.Status,
                o.OrderDate,
                o.ExpectedDate,
                o.CurrencyCode,
                o.ReferenceNumber,
                o.Subtotal,
                o.TaxTotal,
                o.GrandTotal,
                o.Lines.Count,
                o.CreatedAtUtc,
                o.SubmittedAtUtc))
            .ToListAsync(ct);

        return new PagedResult<PurchaseOrderSummaryDto>(items, page, pageSize, totalCount);
    }

    public async Task<PurchaseOrderDto?> GetOrderByIdAsync(Guid id, CancellationToken ct = default)
    {
        var order = await _dbContext.PurchaseOrders
            .AsNoTracking()
            .Include(o => o.Lines)
            .Include(o => o.Receipts)
            .ThenInclude(r => r.Lines)
            .FirstOrDefaultAsync(o => o.Id == id, ct);

        return order is null ? null : Map(order);
    }

    public async Task<PurchaseOrderDto> CreateOrderAsync(
        CreatePurchaseOrderRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var supplier = await _dbContext.Suppliers
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == request.SupplierId, ct)
            ?? throw new PurchasingDomainException(
                PurchasingErrorKind.NotFound,
                $"Supplier {request.SupplierId} was not found.");

        if (!supplier.IsActive)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Supplier '{supplier.Name}' is inactive and cannot be used for new purchase orders.");
        }

        await EnsurePostingDateOpenAsync(request.OrderDate, ct);

        var resolvedLines = await ResolveLinesAsync(request.Lines, ct);

        var currency = !string.IsNullOrWhiteSpace(request.CurrencyCode)
            ? request.CurrencyCode.Trim().ToUpperInvariant()
            : supplier.CurrencyCode;

        if (string.IsNullOrWhiteSpace(currency))
        {
            var settings = await _organizationQueryService.GetCompanySettingsAsync(ct);
            currency = settings?.BaseCurrencyCode ?? "USD";
        }

        var orderNumber = await AllocateOrderNumberAsync(request.OrderDate, ct);

        var order = PurchaseOrder.Create(
            orderNumber,
            supplier.Id,
            supplier.Name,
            request.OrderDate,
            request.ExpectedDate,
            currency,
            request.ReferenceNumber,
            request.Notes,
            resolvedLines);

        _dbContext.PurchaseOrders.Add(order);
        await _dbContext.SaveChangesAsync(ct);
        return Map(order);
    }

    public async Task<PurchaseOrderDto> UpdateOrderAsync(
        Guid id,
        UpdatePurchaseOrderRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var order = await _dbContext.PurchaseOrders
            .Include(o => o.Lines)
            .Include(o => o.Receipts)
            .ThenInclude(r => r.Lines)
            .FirstOrDefaultAsync(o => o.Id == id, ct)
            ?? throw new PurchasingDomainException(
                PurchasingErrorKind.NotFound,
                $"Purchase order {id} was not found.");

        var supplier = await _dbContext.Suppliers
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == request.SupplierId, ct)
            ?? throw new PurchasingDomainException(
                PurchasingErrorKind.NotFound,
                $"Supplier {request.SupplierId} was not found.");

        if (!supplier.IsActive)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Supplier '{supplier.Name}' is inactive.");
        }

        await EnsurePostingDateOpenAsync(request.OrderDate, ct);

        var resolvedLines = await ResolveLinesAsync(request.Lines, ct);

        var currency = !string.IsNullOrWhiteSpace(request.CurrencyCode)
            ? request.CurrencyCode.Trim().ToUpperInvariant()
            : supplier.CurrencyCode;

        order.UpdateDraft(
            supplier.Id,
            supplier.Name,
            request.OrderDate,
            request.ExpectedDate,
            currency,
            request.ReferenceNumber,
            request.Notes,
            resolvedLines);

        await _dbContext.SaveChangesAsync(ct);
        return Map(order);
    }

    public async Task<PurchaseOrderDto> SubmitOrderAsync(Guid id, CancellationToken ct = default)
    {
        var order = await _dbContext.PurchaseOrders
            .Include(o => o.Lines)
            .Include(o => o.Receipts)
            .ThenInclude(r => r.Lines)
            .FirstOrDefaultAsync(o => o.Id == id, ct)
            ?? throw new PurchasingDomainException(
                PurchasingErrorKind.NotFound,
                $"Purchase order {id} was not found.");

        await EnsurePostingDateOpenAsync(order.OrderDate, ct);

        order.Submit(_timeProvider.GetUtcNow());
        await _dbContext.SaveChangesAsync(ct);
        return Map(order);
    }

    public async Task<PurchaseOrderDto> CancelOrderAsync(Guid id, CancellationToken ct = default)
    {
        var order = await _dbContext.PurchaseOrders
            .Include(o => o.Lines)
            .Include(o => o.Receipts)
            .ThenInclude(r => r.Lines)
            .FirstOrDefaultAsync(o => o.Id == id, ct)
            ?? throw new PurchasingDomainException(
                PurchasingErrorKind.NotFound,
                $"Purchase order {id} was not found.");

        order.Cancel(_timeProvider.GetUtcNow());
        await _dbContext.SaveChangesAsync(ct);
        return Map(order);
    }

    private async Task EnsurePostingDateOpenAsync(DateOnly date, CancellationToken ct)
    {
        var period = await _organizationQueryService.GetFiscalPeriodForDateAsync(date, ct);
        if (period is not null && !string.Equals(period.Status, "Open", StringComparison.OrdinalIgnoreCase))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Fiscal period '{period.Name}' for date {date:yyyy-MM-dd} is {period.Status} and does not allow posting.");
        }
    }

    private async Task<string> AllocateOrderNumberAsync(DateOnly orderDate, CancellationToken ct)
    {
        try
        {
            var allocated = await _numberSequenceService.AllocateNextAsync("PO", orderDate, ct);
            return allocated.FormattedNumber;
        }
        catch
        {
            return $"PO-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
        }
    }

    private async Task<List<(Guid ProductId, string ProductSku, string ProductName, string UnitAbbreviation, decimal OrderedQuantity, decimal UnitPrice, decimal TaxRatePercent, string? Notes)>> ResolveLinesAsync(
        IReadOnlyList<PurchaseOrderLineInput>? lines,
        CancellationToken ct)
    {
        if (lines is null || lines.Count == 0)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Purchase order must contain at least one line.");
        }

        var productIds = lines.Select(l => l.ProductId).Distinct().ToArray();
        var products = await _catalogQueryService.GetProductsByIdsAsync(productIds, ct);

        var result = new List<(Guid, string, string, string, decimal, decimal, decimal, string?)>(lines.Count);
        foreach (var line in lines)
        {
            if (!products.TryGetValue(line.ProductId, out var product))
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.NotFound,
                    $"Product {line.ProductId} was not found in catalog.");
            }

            if (!product.IsActive || !product.UnitIsActive)
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.Conflict,
                    $"Product '{product.Sku} - {product.Name}' or its unit of measure is inactive.");
            }

            result.Add((
                product.Id,
                product.Sku,
                product.Name,
                product.UnitAbbreviation,
                line.OrderedQuantity,
                line.UnitPrice,
                line.TaxRatePercent,
                line.Notes));
        }

        return result;
    }

    internal static PurchaseOrderDto Map(PurchaseOrder o) =>
        new(
            o.Id,
            o.OrderNumber,
            o.SupplierId,
            o.SupplierName,
            o.Status,
            o.OrderDate,
            o.ExpectedDate,
            o.CurrencyCode,
            o.ReferenceNumber,
            o.Notes,
            o.Subtotal,
            o.TaxTotal,
            o.GrandTotal,
            o.CreatedAtUtc,
            o.UpdatedAtUtc,
            o.SubmittedAtUtc,
            o.CancelledAtUtc,
            o.Lines
                .OrderBy(l => l.LineNumber)
                .Select(l => new PurchaseOrderLineDto(
                    l.Id,
                    l.LineNumber,
                    l.ProductId,
                    l.ProductSku,
                    l.ProductName,
                    l.UnitAbbreviation,
                    l.OrderedQuantity,
                    l.ReceivedQuantity,
                    l.RemainingQuantity,
                    l.UnitPrice,
                    l.TaxRatePercent,
                    l.LineSubtotal,
                    l.TaxAmount,
                    l.LineTotal,
                    l.Notes))
                .ToList(),
            o.Receipts
                .OrderByDescending(r => r.ReceivedAtUtc)
                .Select(MapReceipt)
                .ToList());

    internal static GoodsReceiptDto MapReceipt(GoodsReceipt r) =>
        new(
            r.Id,
            r.ReceiptNumber,
            r.PurchaseOrderId,
            r.WarehouseId,
            r.StorageLocationId,
            r.ReceiptDate,
            r.ReferenceNumber,
            r.Notes,
            r.ReceivedAtUtc,
            r.Lines
                .Select(l => new GoodsReceiptLineDto(
                    l.Id,
                    l.PurchaseOrderLineId,
                    l.ProductId,
                    l.ProductSku,
                    l.ProductName,
                    l.UnitAbbreviation,
                    l.QuantityReceived,
                    l.UnitCost,
                    l.InventoryMovementId,
                    l.BalanceOnHand,
                    l.TotalValueChange))
                .ToList());
}
