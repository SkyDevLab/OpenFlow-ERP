using OpenFlowErp.Modules.Inventory.Domain;

namespace OpenFlowErp.Modules.Inventory.Application;

public sealed record RecentStockMovementDto(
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
    DateTimeOffset OccurredAtUtc);

public sealed record InventoryDashboardDto(
    decimal TotalQuantityOnHand,
    decimal TotalInventoryValue,
    string? CurrencyCode,
    int ActiveWarehouseCount,
    int TotalWarehouseCount,
    int StockedProductCount,
    int ZeroStockAccountCount,
    IReadOnlyList<RecentStockMovementDto> RecentMovements);

public sealed record ValuedStockItemDto(
    Guid BalanceId,
    Guid ProductId,
    string ProductSku,
    string ProductName,
    Guid WarehouseId,
    string WarehouseCode,
    Guid? StorageLocationId,
    string? StorageLocationCode,
    decimal QuantityOnHand,
    decimal MovingAverageUnitCost,
    decimal TotalValue,
    string? CurrencyCode,
    DateTimeOffset? UpdatedAtUtc);
