using OpenFlowErp.Modules.Sales.Domain;

namespace OpenFlowErp.Modules.Sales.Application;

public sealed record CustomerPaymentAllocationDto(
    Guid Id,
    Guid SalesInvoiceId,
    string InvoiceNumber,
    decimal AllocatedAmount);

public sealed record CustomerPaymentSummaryDto(
    Guid Id,
    string PaymentNumber,
    Guid CustomerId,
    string CustomerName,
    DateOnly PaymentDate,
    string CurrencyCode,
    string PaymentMethod,
    string? ReferenceNumber,
    decimal Amount,
    decimal AllocatedAmount,
    decimal UnallocatedAmount,
    string CashOrBankAccountCode,
    string? ReceivableAccountCode,
    string Status,
    Guid? PostedJournalId,
    string? PostedJournalNumber,
    DateTimeOffset CreatedAtUtc);

public sealed record CustomerPaymentDetailDto(
    Guid Id,
    string PaymentNumber,
    Guid CustomerId,
    string CustomerName,
    DateOnly PaymentDate,
    string CurrencyCode,
    string PaymentMethod,
    string? ReferenceNumber,
    string? Notes,
    decimal Amount,
    decimal AllocatedAmount,
    decimal UnallocatedAmount,
    string CashOrBankAccountCode,
    string? ReceivableAccountCode,
    string Status,
    Guid? PostedJournalId,
    string? PostedJournalNumber,
    DateTimeOffset? PostedAtUtc,
    Guid? ReversedJournalId,
    DateTimeOffset? ReversedAtUtc,
    string? ReversalReason,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    IReadOnlyList<CustomerPaymentAllocationDto> Allocations);

public sealed record CustomerPaymentAllocationRequest(
    Guid SalesInvoiceId,
    decimal AllocatedAmount);

public sealed record CreateCustomerPaymentRequest(
    Guid CustomerId,
    DateOnly PaymentDate,
    string? CurrencyCode,
    string PaymentMethod,
    string? ReferenceNumber,
    string? Notes,
    decimal Amount,
    string CashOrBankAccountCode,
    string? ReceivableAccountCode = null,
    IReadOnlyList<CustomerPaymentAllocationRequest>? Allocations = null);

public sealed record AllocateCustomerPaymentRequest(
    IReadOnlyList<CustomerPaymentAllocationRequest> Allocations);

public sealed record ReverseCustomerPaymentRequest(
    string Reason,
    DateOnly? ReversalDate = null);

internal static class CustomerPaymentMappings
{
    public static CustomerPaymentSummaryDto ToSummaryDto(this CustomerPayment p) => new(
        p.Id,
        p.PaymentNumber,
        p.CustomerId,
        p.CustomerNameSnapshot,
        p.PaymentDate,
        p.CurrencyCode,
        p.PaymentMethod,
        p.ReferenceNumber,
        p.Amount,
        p.AllocatedAmount,
        p.UnallocatedAmount,
        p.CashOrBankAccountCode,
        p.ReceivableAccountCode,
        p.Status.ToString(),
        p.PostedJournalId,
        p.PostedJournalNumber,
        p.CreatedAtUtc);

    public static CustomerPaymentDetailDto ToDetailDto(this CustomerPayment p) => new(
        p.Id,
        p.PaymentNumber,
        p.CustomerId,
        p.CustomerNameSnapshot,
        p.PaymentDate,
        p.CurrencyCode,
        p.PaymentMethod,
        p.ReferenceNumber,
        p.Notes,
        p.Amount,
        p.AllocatedAmount,
        p.UnallocatedAmount,
        p.CashOrBankAccountCode,
        p.ReceivableAccountCode,
        p.Status.ToString(),
        p.PostedJournalId,
        p.PostedJournalNumber,
        p.PostedAtUtc,
        p.ReversedJournalId,
        p.ReversedAtUtc,
        p.ReversalReason,
        p.CreatedAtUtc,
        p.UpdatedAtUtc,
        p.Allocations
            .OrderBy(a => a.InvoiceNumberSnapshot, StringComparer.Ordinal)
            .Select(a => new CustomerPaymentAllocationDto(
                a.Id,
                a.SalesInvoiceId,
                a.InvoiceNumberSnapshot,
                a.AllocatedAmount))
            .ToList());
}
