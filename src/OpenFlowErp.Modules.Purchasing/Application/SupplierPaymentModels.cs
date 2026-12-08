using OpenFlowErp.Modules.Purchasing.Domain;

namespace OpenFlowErp.Modules.Purchasing.Application;

public sealed record SupplierPaymentAllocationInput(
    Guid PurchaseBillId,
    decimal AllocatedAmount);

public sealed record CreateSupplierPaymentRequest(
    Guid SupplierId,
    DateOnly PaymentDate,
    decimal Amount,
    string CashOrBankAccountCode,
    string PaymentMethod = "BankTransfer",
    string? CurrencyCode = null,
    string? PayableAccountCode = null,
    string? ReferenceNumber = null,
    string? Notes = null,
    IReadOnlyList<SupplierPaymentAllocationInput>? Allocations = null);

public sealed record AllocateSupplierPaymentRequest(
    IReadOnlyList<SupplierPaymentAllocationInput> Allocations);

public sealed record ReverseSupplierPaymentRequest(
    string Reason,
    DateOnly? ReversalDate = null);

public sealed record SupplierPaymentAllocationDto(
    Guid Id,
    Guid PurchaseBillId,
    string BillNumberSnapshot,
    decimal AllocatedAmount);

public sealed record SupplierPaymentSummaryDto(
    Guid Id,
    string PaymentNumber,
    Guid SupplierId,
    string SupplierNameSnapshot,
    DateOnly PaymentDate,
    string CurrencyCode,
    string PaymentMethod,
    string? ReferenceNumber,
    decimal Amount,
    decimal AllocatedAmount,
    decimal UnallocatedAmount,
    string CashOrBankAccountCode,
    string? PayableAccountCode,
    SupplierPaymentStatus Status,
    Guid? PostedJournalId,
    string? PostedJournalNumber,
    int AllocationCount,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? PostedAtUtc,
    DateTimeOffset? ReversedAtUtc);

public sealed record SupplierPaymentDto(
    Guid Id,
    string PaymentNumber,
    Guid SupplierId,
    string SupplierNameSnapshot,
    DateOnly PaymentDate,
    string CurrencyCode,
    string PaymentMethod,
    string? ReferenceNumber,
    string? Notes,
    decimal Amount,
    decimal AllocatedAmount,
    decimal UnallocatedAmount,
    string CashOrBankAccountCode,
    string? PayableAccountCode,
    SupplierPaymentStatus Status,
    Guid? PostedJournalId,
    string? PostedJournalNumber,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    DateTimeOffset? PostedAtUtc,
    Guid? ReversedJournalId,
    DateTimeOffset? ReversedAtUtc,
    string? ReversalReason,
    IReadOnlyList<SupplierPaymentAllocationDto> Allocations);
