using OpenFlowErp.Modules.Inventory.Contracts;

namespace OpenFlowErp.Modules.Inventory.Application;

internal sealed class InventoryStockOperationService : IInventoryStockOperationService
{
    private readonly InventoryStockService _stockService;

    public InventoryStockOperationService(InventoryStockService stockService)
    {
        _stockService = stockService;
    }

    public async Task<InventoryStockOperationDto> RecordReceiptAsync(
        string idempotencyKey,
        InventoryReceiptCommand command,
        CancellationToken ct = default)
    {
        var (result, _) = await _stockService.RecordReceiptAsync(
            idempotencyKey,
            new StockChangeRequest(
                command.ProductId,
                command.WarehouseId,
                command.StorageLocationId,
                command.Quantity,
                command.ReferenceNumber,
                command.Reason,
                command.OccurredAtUtc,
                command.UnitCost),
            ct);

        return new InventoryStockOperationDto(
            result.MovementId,
            result.ProductId,
            result.WarehouseId,
            result.StorageLocationId,
            result.Quantity,
            result.BalanceOnHand,
            result.UnitCost,
            result.TotalValueChange,
            result.CurrencyCode,
            result.OccurredAtUtc);
    }

    public async Task<InventoryStockOperationDto> RecordIssueAsync(
        string idempotencyKey,
        InventoryIssueCommand command,
        CancellationToken ct = default)
    {
        var (result, _) = await _stockService.RecordIssueAsync(
            idempotencyKey,
            new StockChangeRequest(
                command.ProductId,
                command.WarehouseId,
                command.StorageLocationId,
                command.Quantity,
                command.ReferenceNumber,
                command.Reason,
                command.OccurredAtUtc),
            ct);

        return new InventoryStockOperationDto(
            result.MovementId,
            result.ProductId,
            result.WarehouseId,
            result.StorageLocationId,
            result.Quantity,
            result.BalanceOnHand,
            result.UnitCost,
            result.TotalValueChange,
            result.CurrencyCode,
            result.OccurredAtUtc);
    }
}
