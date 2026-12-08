using OpenFlowErp.Modules.Purchasing.Domain;

namespace OpenFlowErp.Modules.Purchasing.Application;

public sealed record CreatePurchaseBillLineInput(
    Guid ProductId,
    decimal Quantity,
    decimal UnitPrice,
    string ExpenseAccountCode,
    decimal DiscountAmount = 0m,
    decimal TaxRatePercent = 0m,
    Guid? PurchaseOrderLineId = null,
    Guid? GoodsReceiptLineId = null);

public sealed record CreatePurchaseBillRequest(
    Guid SupplierId,
    string SupplierInvoiceNumber,
    DateOnly BillDate,
    DateOnly? DueDate,
    string? CurrencyCode,
    string? PayableAccountCode,
    string? TaxAccountCode,
    string? Notes,
    IReadOnlyList<CreatePurchaseBillLineInput> Lines,
    Guid? PurchaseOrderId = null,
    Guid? GoodsReceiptId = null);

public sealed record CreatePurchaseBillFromOrderLineInput(
    Guid PurchaseOrderLineId,
    decimal Quantity,
    string ExpenseAccountCode,
    decimal? UnitPrice = null,
    decimal DiscountAmount = 0m,
    decimal? TaxRatePercent = null,
    Guid? GoodsReceiptLineId = null);

public sealed record CreatePurchaseBillFromOrderRequest(
    string SupplierInvoiceNumber,
    DateOnly BillDate,
    DateOnly? DueDate,
    string? PayableAccountCode,
    string? TaxAccountCode,
    string? Notes,
    IReadOnlyList<CreatePurchaseBillFromOrderLineInput> Lines,
    Guid? GoodsReceiptId = null);

public sealed record PostPurchaseBillRequest(
    string? PayableAccountCode = null,
    string? TaxAccountCode = null,
    DateOnly? PostingDate = null,
    string? Notes = null);

public sealed record PurchaseBillLineDto(
    Guid Id,
    int LineNumber,
    Guid? PurchaseOrderLineId,
    Guid? GoodsReceiptLineId,
    Guid ProductId,
    string ProductSku,
    string ProductName,
    string UnitAbbreviation,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    decimal TaxRatePercent,
    decimal LineSubtotal,
    decimal TaxAmount,
    decimal LineTotal,
    string ExpenseAccountCode);

public sealed record PurchaseBillSummaryDto(
    Guid Id,
    string BillNumber,
    Guid SupplierId,
    string SupplierName,
    Guid? PurchaseOrderId,
    Guid? GoodsReceiptId,
    string SupplierInvoiceNumber,
    DateOnly BillDate,
    DateOnly DueDate,
    string CurrencyCode,
    PurchaseBillStatus Status,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal TaxTotal,
    decimal GrandTotal,
    decimal PaidAmount,
    decimal OutstandingAmount,
    Guid? PostedJournalId,
    string? PostedJournalNumber,
    int LineCount,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? PostedAtUtc);

public sealed record PurchaseBillDto(
    Guid Id,
    string BillNumber,
    Guid SupplierId,
    string SupplierName,
    Guid? PurchaseOrderId,
    Guid? GoodsReceiptId,
    string SupplierInvoiceNumber,
    DateOnly BillDate,
    DateOnly DueDate,
    string CurrencyCode,
    string? Notes,
    string? PayableAccountCode,
    string? TaxAccountCode,
    PurchaseBillStatus Status,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal TaxTotal,
    decimal GrandTotal,
    decimal PaidAmount,
    decimal OutstandingAmount,
    Guid? PostedJournalId,
    string? PostedJournalNumber,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    DateTimeOffset? SubmittedAtUtc,
    DateTimeOffset? PostedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    IReadOnlyList<PurchaseBillLineDto> Lines);
