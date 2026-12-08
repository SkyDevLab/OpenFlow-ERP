import { httpClient } from './httpClient';
import { PagedResult } from './inventoryTypes';
import { normalizePurchaseBillStatus } from './purchaseBillsApi';

export type SupplierPaymentStatus = 'Draft' | 'Posted' | 'Reversed' | 'Cancelled';

export function normalizeSupplierPaymentStatus(status: string | number): SupplierPaymentStatus {
  if (typeof status === 'number') {
    switch (status) {
      case 1:
        return 'Draft';
      case 2:
        return 'Posted';
      case 3:
        return 'Reversed';
      case 4:
        return 'Cancelled';
      default:
        return 'Draft';
    }
  }
  const trimmed = status.trim().toLowerCase();
  switch (trimmed) {
    case '1':
    case 'draft':
      return 'Draft';
    case '2':
    case 'posted':
      return 'Posted';
    case '3':
    case 'reversed':
      return 'Reversed';
    case '4':
    case 'cancelled':
      return 'Cancelled';
    default:
      return 'Draft';
  }
}

export interface SupplierPaymentAllocationInput {
  purchaseBillId: string;
  allocatedAmount: number;
}

export interface SupplierPaymentAllocationDto {
  id: string;
  purchaseBillId: string;
  billNumberSnapshot: string;
  allocatedAmount: number;
}

export interface SupplierPaymentSummaryDto {
  id: string;
  paymentNumber: string;
  supplierId: string;
  supplierNameSnapshot: string;
  paymentDate: string;
  currencyCode: string;
  paymentMethod: string;
  referenceNumber?: string | null;
  amount: number;
  allocatedAmount: number;
  unallocatedAmount: number;
  cashOrBankAccountCode: string;
  payableAccountCode?: string | null;
  status: SupplierPaymentStatus | number | string;
  postedJournalId?: string | null;
  postedJournalNumber?: string | null;
  allocationCount: number;
  createdAtUtc: string;
  postedAtUtc?: string | null;
  reversedAtUtc?: string | null;
}

export interface SupplierPaymentDto {
  id: string;
  paymentNumber: string;
  supplierId: string;
  supplierNameSnapshot: string;
  paymentDate: string;
  currencyCode: string;
  paymentMethod: string;
  referenceNumber?: string | null;
  notes?: string | null;
  amount: number;
  allocatedAmount: number;
  unallocatedAmount: number;
  cashOrBankAccountCode: string;
  payableAccountCode?: string | null;
  status: SupplierPaymentStatus | number | string;
  postedJournalId?: string | null;
  postedJournalNumber?: string | null;
  createdAtUtc: string;
  updatedAtUtc?: string | null;
  postedAtUtc?: string | null;
  reversedJournalId?: string | null;
  reversedAtUtc?: string | null;
  reversalReason?: string | null;
  allocations: SupplierPaymentAllocationDto[];
}

export interface CreateSupplierPaymentRequest {
  supplierId: string;
  paymentDate: string;
  amount: number;
  cashOrBankAccountCode: string;
  paymentMethod: string;
  currencyCode?: string | null;
  payableAccountCode?: string | null;
  referenceNumber?: string | null;
  notes?: string | null;
  allocations?: SupplierPaymentAllocationInput[];
}

export interface AllocateSupplierPaymentRequest {
  allocations: SupplierPaymentAllocationInput[];
}

export interface ReverseSupplierPaymentRequest {
  reason: string;
  reversalDate?: string | null;
}

export interface SupplierPaymentListParams {
  supplierId?: string;
  status?: string | number;
  search?: string;
  page?: number;
  pageSize?: number;
}

function roundCurrency(value: number): number {
  return Math.round(value * 10000) / 10000;
}

export function computeTotalAllocated(
  allocations: ReadonlyArray<{ allocatedAmount: number }>
): number {
  let total = 0;
  for (const item of allocations) {
    if (Number.isFinite(item.allocatedAmount) && item.allocatedAmount > 0) {
      total += item.allocatedAmount;
    }
  }
  return roundCurrency(total);
}

export function computeUnappliedAmount(
  paymentAmount: number,
  allocations: ReadonlyArray<{ allocatedAmount: number }>
): number {
  const safeAmount = Number.isFinite(paymentAmount) && paymentAmount > 0 ? paymentAmount : 0;
  const allocated = computeTotalAllocated(allocations);
  return roundCurrency(safeAmount - allocated);
}

export function isBillPayableStatus(status: string | number): boolean {
  const normalized = normalizePurchaseBillStatus(status);
  return normalized === 'posted' || normalized === 'partiallypaid' || normalized === 'overdue';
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

export function getSupplierPayments(
  params: SupplierPaymentListParams = {},
  signal?: AbortSignal
): Promise<PagedResult<SupplierPaymentSummaryDto>> {
  const query = buildQuery({
    supplierId: params.supplierId || undefined,
    status: params.status !== undefined && params.status !== '' ? params.status : undefined,
    search: params.search?.trim() || undefined,
    page: params.page ?? 1,
    pageSize: params.pageSize ?? 20
  });
  return httpClient.request<PagedResult<SupplierPaymentSummaryDto>>(
    `/api/purchasing/payments?${query}`,
    { signal }
  );
}

export function getSupplierPaymentById(
  id: string,
  signal?: AbortSignal
): Promise<SupplierPaymentDto> {
  return httpClient.request<SupplierPaymentDto>(
    `/api/purchasing/payments/${encodeURIComponent(id)}`,
    { signal }
  );
}

export function createSupplierPayment(
  req: CreateSupplierPaymentRequest,
  idempotencyKey?: string
): Promise<SupplierPaymentDto> {
  return httpClient.request<SupplierPaymentDto>('/api/purchasing/payments', {
    method: 'POST',
    headers: {
      'Idempotency-Key': idempotencyKey ?? crypto.randomUUID()
    },
    body: JSON.stringify(req)
  });
}

export function allocateSupplierPayment(
  id: string,
  req: AllocateSupplierPaymentRequest
): Promise<SupplierPaymentDto> {
  return httpClient.request<SupplierPaymentDto>(
    `/api/purchasing/payments/${encodeURIComponent(id)}/allocate`,
    {
      method: 'POST',
      body: JSON.stringify(req)
    }
  );
}

export function postSupplierPayment(
  id: string,
  idempotencyKey?: string
): Promise<SupplierPaymentDto> {
  return httpClient.request<SupplierPaymentDto>(
    `/api/purchasing/payments/${encodeURIComponent(id)}/post`,
    {
      method: 'POST',
      headers: {
        'Idempotency-Key': idempotencyKey ?? crypto.randomUUID()
      }
    }
  );
}

export function cancelSupplierPayment(id: string): Promise<SupplierPaymentDto> {
  return httpClient.request<SupplierPaymentDto>(
    `/api/purchasing/payments/${encodeURIComponent(id)}/cancel`,
    {
      method: 'POST'
    }
  );
}

export function reverseSupplierPayment(
  id: string,
  req: ReverseSupplierPaymentRequest
): Promise<SupplierPaymentDto> {
  return httpClient.request<SupplierPaymentDto>(
    `/api/purchasing/payments/${encodeURIComponent(id)}/reverse`,
    {
      method: 'POST',
      body: JSON.stringify(req)
    }
  );
}
