using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Modules.Catalog.Contracts;
using OpenFlowErp.Modules.Inventory.Contracts;
using OpenFlowErp.Modules.Organization.Contracts;
using OpenFlowErp.Modules.Sales.Domain;
using OpenFlowErp.Modules.Sales.Persistence;

namespace OpenFlowErp.Modules.Sales.Application;

internal sealed class SalesOrderService
{
    private readonly SalesDbContext _db;
    private readonly ICatalogQueryService _catalogQuery;
    private readonly IOrganizationQueryService _organizationQuery;
    private readonly INumberSequenceService _numberSequences;
    private readonly IInventoryStockOperationService _inventoryStockOperations;
    private readonly IModuleTransactionCoordinator _transactionCoordinator;
    private readonly TimeProvider _timeProvider;

    public SalesOrderService(
        SalesDbContext db,
        ICatalogQueryService catalogQuery,
        IOrganizationQueryService organizationQuery,
        INumberSequenceService numberSequences,
        IInventoryStockOperationService inventoryStockOperations,
        IModuleTransactionCoordinator transactionCoordinator,
        TimeProvider timeProvider)
    {
        _db = db;
        _catalogQuery = catalogQuery;
        _organizationQuery = organizationQuery;
        _numberSequences = numberSequences;
        _inventoryStockOperations = inventoryStockOperations;
        _transactionCoordinator = transactionCoordinator;
        _timeProvider = timeProvider;
    }

    public async Task<PagedResult<SalesOrderSummaryDto>> GetSalesOrdersAsync(
        Guid? customerId,
        SalesOrderStatus? status,
        string? search,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        var query = _db.SalesOrders.AsNoTracking();

        if (customerId.HasValue)
        {
            query = query.Where(o => o.CustomerId == customerId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(o => o.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(o =>
                o.OrderNumber.ToLower().Contains(term) ||
                o.CustomerNameSnapshot.ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(o => o.OrderDate)
            .ThenByDescending(o => o.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<SalesOrderSummaryDto>(
            items.Select(o => o.ToSummaryDto()).ToList(),
            page,
            pageSize,
            totalCount);
    }

    public async Task<SalesOrderDetailDto?> GetSalesOrderByIdAsync(Guid id, CancellationToken ct = default)
    {
        var order = await _db.SalesOrders
            .AsNoTracking()
            .Include(o => o.Lines)
            .Include(o => o.Deliveries)
                .ThenInclude(d => d.Lines)
            .FirstOrDefaultAsync(o => o.Id == id, ct);

        return order?.ToDetailDto();
    }

    public async Task<SalesOrderDetailDto> CreateSalesOrderAsync(
        CreateSalesOrderRequest request,
        CancellationToken ct = default)
    {
        var customer = await _db.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.CustomerId, ct)
            ?? throw new SalesDomainException("Customer not found.", SalesErrorKind.NotFound);

        if (!customer.IsActive)
        {
            throw new SalesDomainException("Cannot create a sales order for an inactive customer.", SalesErrorKind.Conflict);
        }

        var lineInputs = await BuildLineInputsAsync(request.Lines, ct);
        var currencyCode = await SalesDocumentHelper.ResolveCurrencyCodeAsync(_organizationQuery, request.CurrencyCode, ct);
        var orderNumber = await SalesDocumentHelper.AllocateNumberAsync(_numberSequences, "SO", request.OrderDate, ct);

        var order = SalesOrder.Create(
            orderNumber,
            customer.Id,
            customer.Name,
            sourceQuotationId: null,
            request.OrderDate,
            request.ExpectedDeliveryDate,
            currencyCode,
            request.Notes,
            lineInputs);

        _db.SalesOrders.Add(order);
        await _db.SaveChangesAsync(ct);

        return order.ToDetailDto();
    }

    public async Task<SalesOrderDetailDto> UpdateSalesOrderAsync(
        Guid id,
        UpdateSalesOrderRequest request,
        CancellationToken ct = default)
    {
        var order = await _db.SalesOrders
            .Include(o => o.Lines)
            .Include(o => o.Deliveries)
                .ThenInclude(d => d.Lines)
            .FirstOrDefaultAsync(o => o.Id == id, ct)
            ?? throw new SalesDomainException("Sales order not found.", SalesErrorKind.NotFound);

        var customer = await _db.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.CustomerId, ct)
            ?? throw new SalesDomainException("Customer not found.", SalesErrorKind.NotFound);

        var lineInputs = await BuildLineInputsAsync(request.Lines, ct);
        var currencyCode = await SalesDocumentHelper.ResolveCurrencyCodeAsync(_organizationQuery, request.CurrencyCode, ct);

        order.UpdateDraft(
            customer.Id,
            customer.Name,
            request.OrderDate,
            request.ExpectedDeliveryDate,
            currencyCode,
            request.Notes,
            lineInputs);

        await _db.SaveChangesAsync(ct);
        return order.ToDetailDto();
    }

    public async Task<SalesOrderDetailDto> ConfirmSalesOrderAsync(Guid id, CancellationToken ct = default)
    {
        var order = await _db.SalesOrders
            .Include(o => o.Lines)
            .Include(o => o.Deliveries)
                .ThenInclude(d => d.Lines)
            .FirstOrDefaultAsync(o => o.Id == id, ct)
            ?? throw new SalesDomainException("Sales order not found.", SalesErrorKind.NotFound);

        order.Confirm(_timeProvider.GetUtcNow());
        await _db.SaveChangesAsync(ct);
        return order.ToDetailDto();
    }

    public async Task<SalesOrderDetailDto> CancelSalesOrderAsync(Guid id, CancellationToken ct = default)
    {
        var order = await _db.SalesOrders
            .Include(o => o.Lines)
            .Include(o => o.Deliveries)
                .ThenInclude(d => d.Lines)
            .FirstOrDefaultAsync(o => o.Id == id, ct)
            ?? throw new SalesDomainException("Sales order not found.", SalesErrorKind.NotFound);

        order.Cancel(_timeProvider.GetUtcNow());
        await _db.SaveChangesAsync(ct);
        return order.ToDetailDto();
    }

    public async Task<SalesOrderDetailDto> RecordDeliveryAsync(
        Guid orderId,
        RecordDeliveryRequest request,
        CancellationToken ct = default)
    {
        if (request.WarehouseId == Guid.Empty)
        {
            throw new SalesDomainException("Warehouse is required for delivery.");
        }

        var deliveredLines = request.Lines?.ToList() ?? [];
        if (deliveredLines.Count == 0)
        {
            throw new SalesDomainException("At least one line with quantity greater than zero is required.");
        }

        if (deliveredLines.Any(l => l.Quantity <= 0m))
        {
            throw new SalesDomainException("Delivery line quantity must be greater than zero.", SalesErrorKind.Validation);
        }

        if (deliveredLines.Select(l => l.SalesOrderLineId).Distinct().Count() != deliveredLines.Count)
        {
            throw new SalesDomainException("Duplicate sales order line IDs are not allowed in a single delivery.");
        }

        var idempotencyKey = request.IdempotencyKey?.Trim();
        if (string.IsNullOrEmpty(idempotencyKey) || idempotencyKey.Length > 128)
        {
            throw new SalesDomainException("An Idempotency-Key (1-128 characters) is required to record a delivery.");
        }

        await using var tx = await _transactionCoordinator.BeginTransactionAsync(ct);

        var order = await _db.SalesOrders
            .Include(o => o.Lines)
            .Include(o => o.Deliveries)
                .ThenInclude(d => d.Lines)
            .FirstOrDefaultAsync(o => o.Id == orderId, ct)
            ?? throw new SalesDomainException("Sales order not found.", SalesErrorKind.NotFound);

        if (order.Deliveries.Any(d => d.IdempotencyKey == idempotencyKey))
        {
            return order.ToDetailDto();
        }

        order.EnsureCanDeliver();

        var nowUtc = _timeProvider.GetUtcNow();
        var deliveryDate = DateOnly.FromDateTime(nowUtc.UtcDateTime);
        var deliveryNumber = await SalesDocumentHelper.AllocateNumberAsync(_numberSequences, "SDN", deliveryDate, ct);

        var deliveryNote = SalesDeliveryNote.Create(
            deliveryNumber,
            order.Id,
            request.WarehouseId,
            request.StorageLocationId,
            nowUtc,
            string.IsNullOrWhiteSpace(request.ReferenceNumber) ? order.OrderNumber : request.ReferenceNumber,
            request.Notes,
            idempotencyKey);

        foreach (var lineReq in deliveredLines)
        {
            var orderLine = order.Lines.FirstOrDefault(l => l.Id == lineReq.SalesOrderLineId)
                ?? throw new SalesDomainException(
                    $"Sales order line '{lineReq.SalesOrderLineId}' was not found on order '{order.OrderNumber}'.",
                    SalesErrorKind.NotFound);

            orderLine.ApplyDeliveredQuantity(lineReq.Quantity);

            var inventoryKey = $"sales-delivery:{order.Id:N}:{idempotencyKey}:{orderLine.Id:N}";
            var issueResult = await _inventoryStockOperations.RecordIssueAsync(
                inventoryKey,
                new InventoryIssueCommand(
                    orderLine.ProductId,
                    request.WarehouseId,
                    request.StorageLocationId,
                    lineReq.Quantity,
                    deliveryNote.DeliveryNumber,
                    $"Sales order delivery {order.OrderNumber}",
                    nowUtc),
                ct);

            var totalCogs = issueResult.TotalValueChange.HasValue
                ? Math.Abs(issueResult.TotalValueChange.Value)
                : (decimal?)null;

            deliveryNote.AddLine(
                orderLine.Id,
                orderLine.ProductId,
                lineReq.Quantity,
                issueResult.MovementId,
                issueResult.UnitCost,
                totalCogs);
        }

        _db.DeliveryNotes.Add(deliveryNote);
        order.RecordDelivery(deliveryNote, nowUtc);
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return order.ToDetailDto();
    }

    private async Task<List<SalesOrderLineInput>> BuildLineInputsAsync(
        IReadOnlyList<SalesDocumentLineRequest> lines,
        CancellationToken ct)
    {
        if (lines is null || lines.Count == 0)
        {
            throw new SalesDomainException("At least one line item is required.");
        }

        var productIds = lines.Select(l => l.ProductId).Where(id => id != Guid.Empty).Distinct().ToList();
        var products = await _catalogQuery.GetProductsByIdsAsync(productIds, ct);

        var result = new List<SalesOrderLineInput>(lines.Count);
        foreach (var line in lines)
        {
            if (!products.TryGetValue(line.ProductId, out var product))
            {
                throw new SalesDomainException($"Product '{line.ProductId}' was not found.", SalesErrorKind.NotFound);
            }

            if (!product.IsActive)
            {
                throw new SalesDomainException($"Product '{product.Sku}' is inactive.", SalesErrorKind.Conflict);
            }

            result.Add(new SalesOrderLineInput(
                product.Id,
                product.Sku,
                product.Name,
                product.UnitAbbreviation,
                line.Quantity,
                line.UnitPrice,
                line.TaxRatePercent,
                line.Notes));
        }

        return result;
    }
}
