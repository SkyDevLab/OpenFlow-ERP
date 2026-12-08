using OpenFlowErp.Modules.Inventory.Domain;

namespace OpenFlowErp.Modules.Inventory.Application;

public sealed record ProductLocationValuationDto(
    Guid BalanceId,
    Guid WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    Guid? StorageLocationId,
    string? StorageLocationCode,
    string? StorageLocationName,
    decimal QuantityOnHand,
    decimal MovingAverageUnitCost,
    decimal TotalValue,
    string? CurrencyCode,
    DateTimeOffset? UpdatedAtUtc);

public sealed record ProductValuationDetailDto(
    Guid ProductId,
    string ProductSku,
    string ProductName,
    string UnitAbbreviation,
    int UnitDecimalPrecision,
    decimal TotalQuantityOnHand,
    decimal TotalInventoryValue,
    decimal WeightedAverageUnitCost,
    string? CurrencyCode,
    IReadOnlyList<ProductLocationValuationDto> Locations);

public sealed record InventoryValuationEntryDto(
    Guid Id,
    Guid ValuationAccountId,
    Guid ProductId,
    Guid WarehouseId,
    string WarehouseCode,
    Guid? StorageLocationId,
    string? StorageLocationCode,
    Guid SourceStockMovementId,
    StockMovementType SourceOperationType,
    decimal QuantityChange,
    decimal UnitCost,
    decimal TotalValueChange,
    string CurrencyCode,
    decimal ResultingQuantity,
    decimal ResultingInventoryValue,
    decimal ResultingMovingAverageUnitCost,
    DateOnly EffectiveDate,
    DateTimeOffset CreatedAtUtc,
    Guid? ReversedValuationEntryId);
