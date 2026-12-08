using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Modules.Inventory.Contracts;
using OpenFlowErp.Modules.Organization.Contracts;
using OpenFlowErp.Modules.Purchasing.Domain;
using OpenFlowErp.Modules.Purchasing.Persistence;

namespace OpenFlowErp.Modules.Purchasing.Application;

internal sealed class GoodsReceiptService
{
    private readonly PurchasingDbContext _dbContext;
    private readonly IModuleTransactionCoordinator _transactionCoordinator;
    private readonly IInventoryStockOperationService _inventoryStockOperationService;
    private readonly IOrganizationQueryService _organizationQueryService;
    private readonly INumberSequenceService _numberSequenceService;
    private readonly TimeProvider _timeProvider;

    public GoodsReceiptService(
        PurchasingDbContext dbContext,
        IModuleTransactionCoordinator transactionCoordinator,
        IInventoryStockOperationService inventoryStockOperationService,
        IOrganizationQueryService organizationQueryService,
        INumberSequenceService numberSequenceService,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _transactionCoordinator = transactionCoordinator;
        _inventoryStockOperationService = inventoryStockOperationService;
        _organizationQueryService = organizationQueryService;
        _numberSequenceService = numberSequenceService;
        _timeProvider = timeProvider;
    }

    public async Task<GoodsReceiptDto> ReceiveAsync(
        Guid purchaseOrderId,
        ReceivePurchaseOrderRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.WarehouseId == Guid.Empty)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "WarehouseId is required to receive goods.");
        }

        if (request.Lines is null || request.Lines.Count == 0)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "At least one receipt line is required.");
        }

        var idempotencyKey = request.IdempotencyKey?.Trim();
        if (string.IsNullOrEmpty(idempotencyKey) || idempotencyKey.Length > 128)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "An Idempotency-Key (1-128 characters) is required to receive goods.");
        }

        var existingReceipt = await _dbContext.GoodsReceipts
            .AsNoTracking()
            .Include(r => r.Lines)
            .FirstOrDefaultAsync(r => r.PurchaseOrderId == purchaseOrderId && r.IdempotencyKey == idempotencyKey, ct);
        if (existingReceipt is not null)
        {
            return PurchaseOrderService.MapReceipt(existingReceipt);
        }

        var period = await _organizationQueryService.GetFiscalPeriodForDateAsync(request.ReceiptDate, ct);
        if (period is not null && !string.Equals(period.Status, "Open", StringComparison.OrdinalIgnoreCase))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Fiscal period '{period.Name}' for receipt date {request.ReceiptDate:yyyy-MM-dd} is {period.Status} and does not allow posting.");
        }

        var order = await _dbContext.PurchaseOrders
            .Include(o => o.Lines)
            .Include(o => o.Receipts)
            .ThenInclude(r => r.Lines)
            .FirstOrDefaultAsync(o => o.Id == purchaseOrderId, ct)
            ?? throw new PurchasingDomainException(
                PurchasingErrorKind.NotFound,
                $"Purchase order {purchaseOrderId} was not found.");

        order.EnsureCanReceive();

        var quantitiesByLineId = new Dictionary<Guid, decimal>();
        foreach (var item in request.Lines)
        {
            if (item.QuantityReceived <= 0)
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.Validation,
                    "Quantity received must be greater than zero.");
            }

            if (!quantitiesByLineId.TryAdd(item.PurchaseOrderLineId, item.QuantityReceived))
            {
                quantitiesByLineId[item.PurchaseOrderLineId] += item.QuantityReceived;
            }
        }

        var now = _timeProvider.GetUtcNow();
        var receiptNumber = await AllocateReceiptNumberAsync(request.ReceiptDate, ct);
        var receipt = GoodsReceipt.Create(
            receiptNumber,
            order.Id,
            request.WarehouseId,
            request.StorageLocationId,
            request.ReceiptDate,
            string.IsNullOrWhiteSpace(request.ReferenceNumber) ? order.OrderNumber : request.ReferenceNumber,
            request.Notes,
            now,
            idempotencyKey);

        foreach (var (lineId, qty) in quantitiesByLineId)
        {
            var poLine = order.Lines.FirstOrDefault(l => l.Id == lineId)
                ?? throw new PurchasingDomainException(
                    PurchasingErrorKind.NotFound,
                    $"Purchase order line {lineId} was not found on order {order.OrderNumber}.");

            if (qty > poLine.RemainingQuantity)
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.Conflict,
                    $"Cannot receive {qty} of {poLine.ProductSku}; only {poLine.RemainingQuantity} remaining.");
            }

            receipt.AddLine(
                poLine.Id,
                poLine.ProductId,
                poLine.ProductSku,
                poLine.ProductName,
                poLine.UnitAbbreviation,
                qty,
                poLine.UnitPrice);
        }

        await using var transaction = await _transactionCoordinator.BeginTransactionAsync(ct);

        foreach (var receiptLine in receipt.Lines)
        {
            var inventoryKey = $"po-receipt:{purchaseOrderId:N}:{idempotencyKey}:{receiptLine.PurchaseOrderLineId:N}";
            var inventoryResult = await _inventoryStockOperationService.RecordReceiptAsync(
                inventoryKey,
                new InventoryReceiptCommand(
                    receiptLine.ProductId,
                    receipt.WarehouseId,
                    receipt.StorageLocationId,
                    receiptLine.QuantityReceived,
                    receiptLine.UnitCost,
                    receipt.ReceiptNumber,
                    $"Goods receipt for PO {order.OrderNumber}",
                    now),
                ct);

            receiptLine.SetInventoryImpact(
                inventoryResult.MovementId,
                inventoryResult.BalanceOnHand,
                inventoryResult.TotalValueChange);
        }

        order.ApplyReceipt(receipt, quantitiesByLineId);
        _dbContext.GoodsReceipts.Add(receipt);
        await _dbContext.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return PurchaseOrderService.MapReceipt(receipt);
    }

    private async Task<string> AllocateReceiptNumberAsync(DateOnly receiptDate, CancellationToken ct)
    {
        try
        {
            var allocated = await _numberSequenceService.AllocateNextAsync("GRN", receiptDate, ct);
            return allocated.FormattedNumber;
        }
        catch
        {
            return $"GRN-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
        }
    }
}
