namespace OpenFlowErp.Modules.Inventory.Contracts;

public sealed record InventoryReceiptCommand(
    Guid ProductId,
    Guid WarehouseId,
    Guid? StorageLocationId,
    decimal Quantity,
    decimal UnitCost,
    string? ReferenceNumber,
    string? Reason,
    DateTimeOffset? OccurredAtUtc = null);

public sealed record InventoryIssueCommand(
    Guid ProductId,
    Guid WarehouseId,
    Guid? StorageLocationId,
    decimal Quantity,
    string? ReferenceNumber,
    string? Reason,
    DateTimeOffset? OccurredAtUtc = null);

public sealed record InventoryStockOperationDto(
    Guid MovementId,
    Guid ProductId,
    Guid WarehouseId,
    Guid? StorageLocationId,
    decimal Quantity,
    decimal BalanceOnHand,
    decimal? UnitCost,
    decimal? TotalValueChange,
    string? CurrencyCode,
    DateTimeOffset OccurredAtUtc);

public interface IInventoryStockOperationService
{
    Task<InventoryStockOperationDto> RecordReceiptAsync(
        string idempotencyKey,
        InventoryReceiptCommand command,
        CancellationToken ct = default);

    Task<InventoryStockOperationDto> RecordIssueAsync(
        string idempotencyKey,
        InventoryIssueCommand command,
        CancellationToken ct = default);
}
