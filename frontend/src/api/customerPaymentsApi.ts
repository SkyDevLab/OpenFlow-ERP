import { httpClient } from './httpClient';
import { PagedResult } from './inventoryTypes';
import { normalizeSalesInvoiceStatus, SalesInvoiceSummaryDto } from './salesInvoicesApi';

export type CustomerPaymentStatus = 'Draft' | 'Posted' | 'Reversed' | 'Cancelled';

export type CustomerPaymentMethod =
  | 'BankTransfer'
  | 'Cash'
  | 'Check'
  | 'Card'
  | 'Other';

export interface CustomerPaymentAllocationDto {
  id: string;
  salesInvoiceId: string;
  invoiceNumber: string;
  allocatedAmount: number;
}

export interface CustomerPaymentSummaryDto {
  id: string;
  paymentNumber: string;
  customerId: string;
  customerName: string;
  paymentDate: string;
  currencyCode: string;
  paymentMethod: string;
  referenceNumber?: string | null;
  amount: number;
  allocatedAmount: number;
  unallocatedAmount: number;
  status: CustomerPaymentStatus | string;
  postedJournalId?: string | null;
  postedJournalNumber?: string | null;
  createdAtUtc: string;
}

export interface CustomerPaymentDetailDto extends CustomerPaymentSummaryDto {
  cashOrBankAccountCode: string;
  receivableAccountCode?: string | null;
  notes?: string | null;
  reversedJournalId?: string | null;
  reversalReason?: string | null;
  postedAtUtc?: string | null;
  reversedAtUtc?: string | null;
  cancelledAtUtc?: string | null;
  updatedAtUtc?: string | null;
  allocations: CustomerPaymentAllocationDto[];
}

export interface CustomerPaymentListParams {
  customerId?: string;
  status?: string;
  search?: string;
  page?: number;
  pageSize?: number;
}

export interface CustomerPaymentAllocationRequest {
  salesInvoiceId: string;
  allocatedAmount: number;
}

export interface CreateCustomerPaymentRequest {
  customerId: string;
  paymentDate: string;
  currencyCode?: string;
  paymentMethod: string;
  referenceNumber?: string | null;
  notes?: string | null;
  amount: number;
  cashOrBankAccountCode: string;
  receivableAccountCode?: string | null;
  allocations?: CustomerPaymentAllocationRequest[];
}

export interface AllocateCustomerPaymentRequest {
  allocations: CustomerPaymentAllocationRequest[];
}

export interface ReverseCustomerPaymentRequest {
  reason: string;
  reversalDate?: string | null;
}

export interface AllocationSummary {
  paymentAmount: number;
  totalAllocated: number;
  unappliedAmount: number;
}

function round4(value: number): number {
  return Math.round(value * 10000) / 10000;
}

export function generateIdempotencyKey(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  return `cp-${Date.now()}-${Math.random().toString(36).slice(2, 10)}`;
}

export function normalizeCustomerPaymentStatus(status: string | number): string {
  if (typeof status === 'number') {
    switch (status) {
      case 1:
        return 'draft';
      case 2:
        return 'posted';
      case 3:
        return 'reversed';
      case 4:
        return 'cancelled';
      default:
        return 'draft';
    }
  }
  const trimmed = status.trim().toLowerCase();
  if (trimmed === '1') return 'draft';
  if (trimmed === '2') return 'posted';
  if (trimmed === '3') return 'reversed';
  if (trimmed === '4') return 'cancelled';
  return trimmed;
}

export function isInvoicePayable(invoice: Pick<SalesInvoiceSummaryDto, 'outstandingAmount' | 'status'>): boolean {
  if (!Number.isFinite(invoice.outstandingAmount) || invoice.outstandingAmount <= 0) {
    return false;
  }
  const normalized = normalizeSalesInvoiceStatus(invoice.status);
  return (
    normalized === 'posted' ||
    normalized === 'partiallypaid' ||
    normalized === 'overdue'
  );
}

export function computeAllocationSummary(
  paymentAmount: number,
  allocations: ReadonlyArray<{ allocatedAmount: number }>
): AllocationSummary {
  const safeAmount = Number.isFinite(paymentAmount) && paymentAmount > 0 ? round4(paymentAmount) : 0;
  let totalAllocated = 0;
  for (const alloc of allocations) {
    if (Number.isFinite(alloc.allocatedAmount) && alloc.allocatedAmount > 0) {
      totalAllocated += alloc.allocatedAmount;
    }
  }
  totalAllocated = round4(totalAllocated);
  const unappliedAmount = round4(safeAmount - totalAllocated);
  return {
    paymentAmount: safeAmount,
    totalAllocated,
    unappliedAmount
  };
}

export function computeRemainingAllocatable(
  unappliedAmount: number,
  invoiceOutstanding: number
): number {
  const safeUnapplied = Number.isFinite(unappliedAmount) && unappliedAmount > 0 ? unappliedAmount : 0;
  const safeOutstanding =
    Number.isFinite(invoiceOutstanding) && invoiceOutstanding > 0 ? invoiceOutstanding : 0;
  return round4(Math.min(safeUnapplied, safeOutstanding));
}

export function validateCustomerPaymentAllocations(
  maxAllocatableAmount: number,
  allocations: ReadonlyArray<{
    salesInvoiceId: string;
    invoiceNumber?: string;
    allocatedAmount: number;
    outstandingAmount: number;
  }>
): string | null {
  let total = 0;
  for (const item of allocations) {
    if (!Number.isFinite(item.allocatedAmount) || item.allocatedAmount < 0) {
      return `Allocation for invoice ${item.invoiceNumber ?? item.salesInvoiceId} cannot be negative.`;
    }
    if (item.allocatedAmount > item.outstandingAmount + 0.0001) {
      return `Allocation for invoice ${item.invoiceNumber ?? item.salesInvoiceId} exceeds its outstanding balance.`;
    }
    total += item.allocatedAmount;
  }
  if (round4(total) > round4(maxAllocatableAmount) + 0.0001) {
    return 'Total allocated amount cannot exceed available payment amount.';
  }
  return null;
}

function buildQuery(params: Record<string, string | number | boolean | undefined>): string {
  const searchParams = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && value !== '') {
      searchParams.set(key, String(value));
    }
  }
  return searchParams.toString();
}

export function getCustomerPayments(
  params: CustomerPaymentListParams = {},
  signal?: AbortSignal
): Promise<PagedResult<CustomerPaymentSummaryDto>> {
  const query = buildQuery({
    customerId: params.customerId,
    status: params.status,
    search: params.search?.trim() || undefined,
    page: params.page ?? 1,
    pageSize: params.pageSize ?? 20
  });
  return httpClient.request<PagedResult<CustomerPaymentSummaryDto>>(
    `/api/sales/payments?${query}`,
    { signal }
  );
}

export function getCustomerPaymentById(
  id: string,
  signal?: AbortSignal
): Promise<CustomerPaymentDetailDto> {
  return httpClient.request<CustomerPaymentDetailDto>(
    `/api/sales/payments/${encodeURIComponent(id)}`,
    { signal }
  );
}

export function createCustomerPayment(
  req: CreateCustomerPaymentRequest,
  idempotencyKey?: string
): Promise<CustomerPaymentDetailDto> {
  return httpClient.request<CustomerPaymentDetailDto>('/api/sales/payments', {
    method: 'POST',
    headers: {
      'Idempotency-Key': idempotencyKey ?? generateIdempotencyKey()
    },
    body: JSON.stringify(req)
  });
}

export function allocateCustomerPayment(
  id: string,
  req: AllocateCustomerPaymentRequest
): Promise<CustomerPaymentDetailDto> {
  return httpClient.request<CustomerPaymentDetailDto>(
    `/api/sales/payments/${encodeURIComponent(id)}/allocate`,
    {
      method: 'POST',
      body: JSON.stringify(req)
    }
  );
}

export function postCustomerPayment(
  id: string,
  idempotencyKey?: string
): Promise<CustomerPaymentDetailDto> {
  return httpClient.request<CustomerPaymentDetailDto>(
    `/api/sales/payments/${encodeURIComponent(id)}/post`,
    {
      method: 'POST',
      headers: {
        'Idempotency-Key': idempotencyKey ?? generateIdempotencyKey()
      }
    }
  );
}

export function cancelCustomerPayment(id: string): Promise<CustomerPaymentDetailDto> {
  return httpClient.request<CustomerPaymentDetailDto>(
    `/api/sales/payments/${encodeURIComponent(id)}/cancel`,
    { method: 'POST' }
  );
}

export function reverseCustomerPayment(
  id: string,
  req: ReverseCustomerPaymentRequest
): Promise<CustomerPaymentDetailDto> {
  return httpClient.request<CustomerPaymentDetailDto>(
    `/api/sales/payments/${encodeURIComponent(id)}/reverse`,
    {
      method: 'POST',
      body: JSON.stringify(req)
    }
  );
}
