using OpenFlowErp.Modules.Sales.Domain;

namespace OpenFlowErp.Modules.Sales.Application;

public sealed record SalesInvoiceLineDto(
    Guid Id,
    int LineNumber,
    Guid? SalesOrderLineId,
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
    string RevenueAccountCode);

public sealed record SalesInvoiceSummaryDto(
    Guid Id,
    string InvoiceNumber,
    Guid CustomerId,
    string CustomerName,
    Guid? SalesOrderId,
    DateOnly InvoiceDate,
    DateOnly DueDate,
    string CurrencyCode,
    string Status,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal TaxTotal,
    decimal GrandTotal,
    decimal PaidAmount,
    decimal OutstandingAmount,
    Guid? PostedJournalId,
    string? PostedJournalNumber,
    DateTimeOffset CreatedAtUtc);

public sealed record SalesInvoiceDetailDto(
    Guid Id,
    string InvoiceNumber,
    Guid CustomerId,
    string CustomerName,
    Guid? SalesOrderId,
    DateOnly InvoiceDate,
    DateOnly DueDate,
    string CurrencyCode,
    string? ReferenceNumber,
    string? Notes,
    string? ReceivableAccountCode,
    string? TaxAccountCode,
    string Status,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal TaxTotal,
    decimal GrandTotal,
    decimal PaidAmount,
    decimal OutstandingAmount,
    Guid? PostedJournalId,
    string? PostedJournalNumber,
    DateTimeOffset? PostedAtUtc,
    DateTimeOffset? SubmittedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    IReadOnlyList<SalesInvoiceLineDto> Lines);

public sealed record CreateSalesInvoiceLineRequest(
    Guid ProductId,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    decimal TaxRatePercent,
    string RevenueAccountCode);

public sealed record CreateSalesInvoiceRequest(
    Guid CustomerId,
    Guid? SalesOrderId,
    DateOnly InvoiceDate,
    DateOnly? DueDate,
    string? CurrencyCode,
    string? ReferenceNumber,
    string? Notes,
    string? ReceivableAccountCode,
    string? TaxAccountCode,
    IReadOnlyList<CreateSalesInvoiceLineRequest> Lines);

public sealed record CreateSalesInvoiceFromOrderLineRequest(
    Guid SalesOrderLineId,
    decimal? Quantity,
    decimal DiscountAmount,
    string RevenueAccountCode);

public sealed record CreateSalesInvoiceFromOrderRequest(
    DateOnly InvoiceDate,
    DateOnly? DueDate,
    string? ReferenceNumber,
    string? Notes,
    string? ReceivableAccountCode,
    string? TaxAccountCode,
    IReadOnlyList<CreateSalesInvoiceFromOrderLineRequest> Lines);

public sealed record PostSalesInvoiceRequest(
    string? ReceivableAccountCode = null,
    string? TaxAccountCode = null);

internal static class SalesInvoiceMappings
{
    public static SalesInvoiceSummaryDto ToSummaryDto(this SalesInvoice inv) => new(
        inv.Id,
        inv.InvoiceNumber,
        inv.CustomerId,
        inv.CustomerNameSnapshot,
        inv.SalesOrderId,
        inv.InvoiceDate,
        inv.DueDate,
        inv.CurrencyCode,
        inv.Status.ToString(),
        inv.Subtotal,
        inv.DiscountTotal,
        inv.TaxTotal,
        inv.GrandTotal,
        inv.PaidAmount,
        inv.OutstandingAmount,
        inv.PostedJournalId,
        inv.PostedJournalNumber,
        inv.CreatedAtUtc);

    public static SalesInvoiceDetailDto ToDetailDto(this SalesInvoice inv) => new(
        inv.Id,
        inv.InvoiceNumber,
        inv.CustomerId,
        inv.CustomerNameSnapshot,
        inv.SalesOrderId,
        inv.InvoiceDate,
        inv.DueDate,
        inv.CurrencyCode,
        inv.ReferenceNumber,
        inv.Notes,
        inv.ReceivableAccountCode,
        inv.TaxAccountCode,
        inv.Status.ToString(),
        inv.Subtotal,
        inv.DiscountTotal,
        inv.TaxTotal,
        inv.GrandTotal,
        inv.PaidAmount,
        inv.OutstandingAmount,
        inv.PostedJournalId,
        inv.PostedJournalNumber,
        inv.PostedAtUtc,
        inv.SubmittedAtUtc,
        inv.CancelledAtUtc,
        inv.CreatedAtUtc,
        inv.UpdatedAtUtc,
        inv.Lines.OrderBy(l => l.LineNumber)
            .Select(l => new SalesInvoiceLineDto(
                l.Id,
                l.LineNumber,
                l.SalesOrderLineId,
                l.ProductId,
                l.ProductSku,
                l.ProductName,
                l.UnitAbbreviation,
                l.Quantity,
                l.UnitPrice,
                l.DiscountAmount,
                l.TaxRatePercent,
                l.LineSubtotal,
                l.TaxAmount,
                l.LineTotal,
                l.RevenueAccountCode))
            .ToList());
}
