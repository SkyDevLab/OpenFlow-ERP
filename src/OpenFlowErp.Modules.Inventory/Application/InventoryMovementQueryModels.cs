using OpenFlowErp.Modules.Inventory.Domain;

namespace OpenFlowErp.Modules.Inventory.Application;

public sealed record DetailedStockMovementDto(
    Guid Id,
    Guid ProductId,
    string ProductSku,
    string ProductName,
    Guid WarehouseId,
    string WarehouseCode,
    Guid? StorageLocationId,
    string? StorageLocationCode,
    StockMovementType MovementType,
    decimal Quantity,
    decimal? UnitCost,
    decimal? TotalValueChange,
    string? CurrencyCode,
    string? ReferenceNumber,
    string? Reason,
    Guid? TransferGroupId,
    Guid? ReversedMovementId,
    DateTimeOffset OccurredAtUtc,
    DateTimeOffset CreatedAtUtc);

public sealed record DetailedStockReconciliationItemDto(
    Guid ProductId,
    string ProductSku,
    string ProductName,
    Guid WarehouseId,
    string WarehouseCode,
    Guid? StorageLocationId,
    string? StorageLocationCode,
    decimal PersistedBalance,
    decimal LedgerBalance,
    bool IsConsistent,
    decimal ValuationQuantity,
    decimal ValuationTotalValue,
    string? CurrencyCode);
