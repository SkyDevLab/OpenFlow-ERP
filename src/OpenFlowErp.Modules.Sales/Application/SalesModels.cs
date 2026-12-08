using OpenFlowErp.Modules.Sales.Domain;

namespace OpenFlowErp.Modules.Sales.Application;

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record CustomerDto(
    Guid Id,
    string Code,
    string Name,
    string? Email,
    string? Phone,
    string? TaxId,
    string? BillingAddress,
    string? ShippingAddress,
    int PaymentTermsDays,
    string? Notes,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

public sealed record CreateCustomerRequest(
    string Code,
    string Name,
    string? Email,
    string? Phone,
    string? TaxId,
    string? BillingAddress,
    string? ShippingAddress,
    int PaymentTermsDays,
    string? Notes);

public sealed record UpdateCustomerRequest(
    string Code,
    string Name,
    string? Email,
    string? Phone,
    string? TaxId,
    string? BillingAddress,
    string? ShippingAddress,
    int PaymentTermsDays,
    string? Notes);

public sealed record SalesDocumentLineRequest(
    Guid ProductId,
    decimal Quantity,
    decimal UnitPrice,
    decimal TaxRatePercent,
    string? Notes);

public sealed record SalesQuotationLineDto(
    Guid Id,
    int LineNumber,
    Guid ProductId,
    string ProductSku,
    string ProductName,
    string UnitAbbreviation,
    decimal Quantity,
    decimal UnitPrice,
    decimal TaxRatePercent,
    decimal LineSubtotal,
    decimal TaxAmount,
    decimal LineTotal,
    string? Notes);

public sealed record SalesQuotationSummaryDto(
    Guid Id,
    string QuotationNumber,
    Guid CustomerId,
    string CustomerName,
    DateOnly QuotationDate,
    DateOnly? ValidUntil,
    string CurrencyCode,
    string Status,
    decimal Subtotal,
    decimal TaxTotal,
    decimal GrandTotal,
    Guid? ConvertedSalesOrderId,
    DateTimeOffset CreatedAtUtc);

public sealed record SalesQuotationDetailDto(
    Guid Id,
    string QuotationNumber,
    Guid CustomerId,
    string CustomerName,
    DateOnly QuotationDate,
    DateOnly? ValidUntil,
    string CurrencyCode,
    string Status,
    decimal Subtotal,
    decimal TaxTotal,
    decimal GrandTotal,
    string? Notes,
    Guid? ConvertedSalesOrderId,
    DateTimeOffset? SentAtUtc,
    DateTimeOffset? ConvertedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    IReadOnlyList<SalesQuotationLineDto> Lines);

public sealed record CreateQuotationRequest(
    Guid CustomerId,
    DateOnly QuotationDate,
    DateOnly? ValidUntil,
    string? CurrencyCode,
    string? Notes,
    IReadOnlyList<SalesDocumentLineRequest> Lines);

public sealed record UpdateQuotationRequest(
    Guid CustomerId,
    DateOnly QuotationDate,
    DateOnly? ValidUntil,
    string? CurrencyCode,
    string? Notes,
    IReadOnlyList<SalesDocumentLineRequest> Lines);

public sealed record SalesOrderLineDto(
    Guid Id,
    int LineNumber,
    Guid ProductId,
    string ProductSku,
    string ProductName,
    string UnitAbbreviation,
    decimal QuantityOrdered,
    decimal QuantityDelivered,
    decimal RemainingQuantity,
    decimal UnitPrice,
    decimal TaxRatePercent,
    decimal LineSubtotal,
    decimal TaxAmount,
    decimal LineTotal,
    string? Notes);

public sealed record SalesDeliveryNoteLineDto(
    Guid Id,
    Guid SalesOrderLineId,
    Guid ProductId,
    decimal QuantityDelivered,
    Guid InventoryMovementId,
    decimal? UnitCost,
    decimal? TotalCogs);

public sealed record SalesDeliveryNoteDto(
    Guid Id,
    string DeliveryNumber,
    Guid SalesOrderId,
    Guid WarehouseId,
    Guid? StorageLocationId,
    DateTimeOffset DeliveredAtUtc,
    string? ReferenceNumber,
    string? Notes,
    IReadOnlyList<SalesDeliveryNoteLineDto> Lines);

public sealed record SalesOrderSummaryDto(
    Guid Id,
    string OrderNumber,
    Guid CustomerId,
    string CustomerName,
    Guid? SourceQuotationId,
    DateOnly OrderDate,
    DateOnly? ExpectedDeliveryDate,
    string CurrencyCode,
    string Status,
    decimal Subtotal,
    decimal TaxTotal,
    decimal GrandTotal,
    DateTimeOffset CreatedAtUtc);

public sealed record SalesOrderDetailDto(
    Guid Id,
    string OrderNumber,
    Guid CustomerId,
    string CustomerName,
    Guid? SourceQuotationId,
    DateOnly OrderDate,
    DateOnly? ExpectedDeliveryDate,
    string CurrencyCode,
    string Status,
    decimal Subtotal,
    decimal TaxTotal,
    decimal GrandTotal,
    string? Notes,
    DateTimeOffset? ConfirmedAtUtc,
    DateTimeOffset? DeliveredAtUtc,
    DateTimeOffset? CancelledAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    IReadOnlyList<SalesOrderLineDto> Lines,
    IReadOnlyList<SalesDeliveryNoteDto> Deliveries);

public sealed record CreateSalesOrderRequest(
    Guid CustomerId,
    DateOnly OrderDate,
    DateOnly? ExpectedDeliveryDate,
    string? CurrencyCode,
    string? Notes,
    IReadOnlyList<SalesDocumentLineRequest> Lines);

public sealed record UpdateSalesOrderRequest(
    Guid CustomerId,
    DateOnly OrderDate,
    DateOnly? ExpectedDeliveryDate,
    string? CurrencyCode,
    string? Notes,
    IReadOnlyList<SalesDocumentLineRequest> Lines);

public sealed record RecordDeliveryLineRequest(
    Guid SalesOrderLineId,
    decimal Quantity);

public sealed record RecordDeliveryRequest(
    Guid WarehouseId,
    Guid? StorageLocationId,
    string? ReferenceNumber,
    string? Notes,
    string? IdempotencyKey,
    IReadOnlyList<RecordDeliveryLineRequest> Lines);

internal static class SalesMappings
{
    public static CustomerDto ToDto(this Customer c) => new(
        c.Id,
        c.Code,
        c.Name,
        c.Email,
        c.Phone,
        c.TaxId,
        c.BillingAddress,
        c.ShippingAddress,
        c.PaymentTermsDays,
        c.Notes,
        c.IsActive,
        c.CreatedAtUtc,
        c.UpdatedAtUtc);

    public static SalesQuotationSummaryDto ToSummaryDto(this SalesQuotation q) => new(
        q.Id,
        q.QuotationNumber,
        q.CustomerId,
        q.CustomerNameSnapshot,
        q.QuotationDate,
        q.ValidUntil,
        q.CurrencyCode,
        q.Status.ToString(),
        q.Subtotal,
        q.TaxTotal,
        q.GrandTotal,
        q.ConvertedSalesOrderId,
        q.CreatedAtUtc);

    public static SalesQuotationDetailDto ToDetailDto(this SalesQuotation q) => new(
        q.Id,
        q.QuotationNumber,
        q.CustomerId,
        q.CustomerNameSnapshot,
        q.QuotationDate,
        q.ValidUntil,
        q.CurrencyCode,
        q.Status.ToString(),
        q.Subtotal,
        q.TaxTotal,
        q.GrandTotal,
        q.Notes,
        q.ConvertedSalesOrderId,
        q.SentAtUtc,
        q.ConvertedAtUtc,
        q.CancelledAtUtc,
        q.CreatedAtUtc,
        q.UpdatedAtUtc,
        q.Lines.OrderBy(l => l.LineNumber)
            .Select(l => new SalesQuotationLineDto(
                l.Id,
                l.LineNumber,
                l.ProductId,
                l.ProductSkuSnapshot,
                l.ProductNameSnapshot,
                l.UnitAbbreviationSnapshot,
                l.Quantity,
                l.UnitPrice,
                l.TaxRatePercent,
                l.LineSubtotal,
                l.TaxAmount,
                l.LineTotal,
                l.Notes))
            .ToList());

    public static SalesOrderSummaryDto ToSummaryDto(this SalesOrder o) => new(
        o.Id,
        o.OrderNumber,
        o.CustomerId,
        o.CustomerNameSnapshot,
        o.SourceQuotationId,
        o.OrderDate,
        o.ExpectedDeliveryDate,
        o.CurrencyCode,
        o.Status.ToString(),
        o.Subtotal,
        o.TaxTotal,
        o.GrandTotal,
        o.CreatedAtUtc);

    public static SalesOrderDetailDto ToDetailDto(this SalesOrder o) => new(
        o.Id,
        o.OrderNumber,
        o.CustomerId,
        o.CustomerNameSnapshot,
        o.SourceQuotationId,
        o.OrderDate,
        o.ExpectedDeliveryDate,
        o.CurrencyCode,
        o.Status.ToString(),
        o.Subtotal,
        o.TaxTotal,
        o.GrandTotal,
        o.Notes,
        o.ConfirmedAtUtc,
        o.DeliveredAtUtc,
        o.CancelledAtUtc,
        o.CreatedAtUtc,
        o.UpdatedAtUtc,
        o.Lines.OrderBy(l => l.LineNumber)
            .Select(l => new SalesOrderLineDto(
                l.Id,
                l.LineNumber,
                l.ProductId,
                l.ProductSkuSnapshot,
                l.ProductNameSnapshot,
                l.UnitAbbreviationSnapshot,
                l.QuantityOrdered,
                l.QuantityDelivered,
                l.RemainingQuantity,
                l.UnitPrice,
                l.TaxRatePercent,
                l.LineSubtotal,
                l.TaxAmount,
                l.LineTotal,
                l.Notes))
            .ToList(),
        o.Deliveries.OrderByDescending(d => d.DeliveredAtUtc)
            .Select(d => new SalesDeliveryNoteDto(
                d.Id,
                d.DeliveryNumber,
                d.SalesOrderId,
                d.WarehouseId,
                d.StorageLocationId,
                d.DeliveredAtUtc,
                d.ReferenceNumber,
                d.Notes,
                d.Lines.Select(dl => new SalesDeliveryNoteLineDto(
                    dl.Id,
                    dl.SalesOrderLineId,
                    dl.ProductId,
                    dl.QuantityDelivered,
                    dl.InventoryMovementId,
                    dl.UnitCost,
                    dl.TotalCogs))
                    .ToList()))
            .ToList());
}
