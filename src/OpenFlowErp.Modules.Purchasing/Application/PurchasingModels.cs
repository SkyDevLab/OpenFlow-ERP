using OpenFlowErp.Modules.Purchasing.Domain;

namespace OpenFlowErp.Modules.Purchasing.Application;

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record SupplierDto(
    Guid Id,
    string Code,
    string Name,
    string? ContactName,
    string? Email,
    string? Phone,
    string? TaxId,
    string? Address,
    int PaymentTermsDays,
    string CurrencyCode,
    bool IsActive,
    string? Notes,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

public sealed record CreateSupplierRequest(
    string Code,
    string Name,
    string? ContactName,
    string? Email,
    string? Phone,
    string? TaxId,
    string? Address,
    int PaymentTermsDays = 30,
    string CurrencyCode = "USD",
    string? Notes = null);

public sealed record UpdateSupplierRequest(
    string Code,
    string Name,
    string? ContactName,
    string? Email,
    string? Phone,
    string? TaxId,
    string? Address,
    int PaymentTermsDays = 30,
    string CurrencyCode = "USD",
    string? Notes = null);

public sealed record PurchaseOrderLineInput(
    Guid ProductId,
    decimal OrderedQuantity,
    decimal UnitPrice,
    decimal TaxRatePercent = 0m,
    string? Notes = null);

public sealed record CreatePurchaseOrderRequest(
    Guid SupplierId,
    DateOnly OrderDate,
    DateOnly? ExpectedDate,
    string? CurrencyCode,
    string? ReferenceNumber,
    string? Notes,
    IReadOnlyList<PurchaseOrderLineInput> Lines);

public sealed record UpdatePurchaseOrderRequest(
    Guid SupplierId,
    DateOnly OrderDate,
    DateOnly? ExpectedDate,
    string? CurrencyCode,
    string? ReferenceNumber,
    string? Notes,
    IReadOnlyList<PurchaseOrderLineInput> Lines);

public sealed record PurchaseOrderLineDto(
    Guid Id,
    int LineNumber,
    Guid ProductId,
    string ProductSku,
    string ProductName,
    string UnitAbbreviation,
    decimal OrderedQuantity,
    decimal ReceivedQuantity,
    decimal RemainingQuantity,
    decimal UnitPrice,
    decimal TaxRatePercent,
    decimal LineSubtotal,
    decimal TaxAmount,
    decimal LineTotal,
    string? Notes);

public sealed record GoodsReceiptLineDto(
    Guid Id,
    Guid PurchaseOrderLineId,
    Guid ProductId,
    string ProductSku,
    string ProductName,
    string UnitAbbreviation,
    decimal QuantityReceived,
    decimal UnitCost,
    Guid? InventoryMovementId,
    decimal? BalanceOnHand,
    decimal? TotalValueChange);

public sealed record GoodsReceiptDto(
    Guid Id,
    string ReceiptNumber,
    Guid PurchaseOrderId,
    Guid WarehouseId,
    Guid? StorageLocationId,
    DateOnly ReceiptDate,
    string? ReferenceNumber,
    string? Notes,
    DateTimeOffset ReceivedAtUtc,
    IReadOnlyList<GoodsReceiptLineDto> Lines);

public sealed record PurchaseOrderSummaryDto(
    Guid Id,
    string OrderNumber,
    Guid SupplierId,
    string SupplierName,
    PurchaseOrderStatus Status,
    DateOnly OrderDate,
    DateOnly? ExpectedDate,
    string CurrencyCode,
    string? ReferenceNumber,
    decimal Subtotal,
    decimal TaxTotal,
    decimal GrandTotal,
    int LineCount,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? SubmittedAtUtc);

public sealed record PurchaseOrderDto(
    Guid Id,
    string OrderNumber,
    Guid SupplierId,
    string SupplierName,
    PurchaseOrderStatus Status,
    DateOnly OrderDate,
    DateOnly? ExpectedDate,
    string CurrencyCode,
    string? ReferenceNumber,
    string? Notes,
    decimal Subtotal,
    decimal TaxTotal,
    decimal GrandTotal,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    DateTimeOffset? SubmittedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    IReadOnlyList<PurchaseOrderLineDto> Lines,
    IReadOnlyList<GoodsReceiptDto> Receipts);

public sealed record ReceivePurchaseOrderLineRequest(
    Guid PurchaseOrderLineId,
    decimal QuantityReceived);

public sealed record ReceivePurchaseOrderRequest(
    Guid WarehouseId,
    Guid? StorageLocationId,
    DateOnly ReceiptDate,
    string? ReferenceNumber,
    string? Notes,
    IReadOnlyList<ReceivePurchaseOrderLineRequest> Lines,
    string? IdempotencyKey = null);
