import { httpClient } from './httpClient';
import { PagedResult } from './inventoryTypes';

export type PurchaseBillStatus =
  | 'Draft'
  | 'Submitted'
  | 'Posted'
  | 'PartiallyPaid'
  | 'Paid'
  | 'Overdue'
  | 'Cancelled';

export function normalizePurchaseBillStatus(status: string | number): string {
  if (typeof status === 'number') {
    switch (status) {
      case 1:
        return 'draft';
      case 2:
        return 'submitted';
      case 3:
        return 'posted';
      case 4:
        return 'partiallypaid';
      case 5:
        return 'paid';
      case 6:
        return 'overdue';
      case 7:
        return 'cancelled';
      default:
        return 'draft';
    }
  }
  const trimmed = status.trim().toLowerCase();
  if (trimmed === '1') return 'draft';
  if (trimmed === '2') return 'submitted';
  if (trimmed === '3') return 'posted';
  if (trimmed === '4') return 'partiallypaid';
  if (trimmed === '5') return 'paid';
  if (trimmed === '6') return 'overdue';
  if (trimmed === '7') return 'cancelled';
  return trimmed;
}

export interface PurchaseBillLineDto {
  id: string;
  lineNumber: number;
  purchaseOrderLineId: string | null;
  goodsReceiptLineId?: string | null;
  productId: string;
  productSku: string;
  productName: string;
  unitAbbreviation: string;
  quantity: number;
  unitPrice: number;
  discountAmount: number;
  taxRatePercent: number;
  lineSubtotal: number;
  taxAmount: number;
  lineTotal: number;
  expenseAccountCode: string;
  expenseAccountName?: string | null;
}

export interface PurchaseBillSummaryDto {
  id: string;
  billNumber: string;
  supplierInvoiceNumber: string;
  purchaseOrderId: string | null;
  purchaseOrderNumber?: string | null;
  supplierId: string;
  supplierName: string;
  billDate: string;
  dueDate: string;
  currencyCode: string;
  status: string | number;
  subtotal: number;
  discountTotal?: number;
  taxTotal: number;
  grandTotal: number;
  paidAmount?: number;
  outstandingAmount: number;
  postedJournalId?: string | null;
  postedJournalNumber?: string | null;
  createdAtUtc: string;
}

export interface PurchaseBillDetailDto extends PurchaseBillSummaryDto {
  goodsReceiptId: string | null;
  payableAccountCode: string | null;
  taxAccountCode: string | null;
  notes: string | null;
  postedJournalId: string | null;
  submittedAtUtc: string | null;
  postedAtUtc: string | null;
  cancelledAtUtc: string | null;
  updatedAtUtc: string | null;
  lines: PurchaseBillLineDto[];
}

export interface PurchaseBillListParams {
  supplierId?: string;
  purchaseOrderId?: string;
  status?: string;
  search?: string;
  page?: number;
  pageSize?: number;
}

export interface CreatePurchaseBillLineRequest {
  purchaseOrderLineId: string;
  goodsReceiptLineId?: string | null;
  quantity: number;
  unitPrice?: number | null;
  discountAmount: number;
  taxRatePercent: number;
  expenseAccountCode: string;
}

export interface CreatePurchaseBillRequest {
  supplierInvoiceNumber: string;
  goodsReceiptId?: string | null;
  billDate: string;
  dueDate: string;
  payableAccountCode?: string | null;
  taxAccountCode?: string | null;
  notes?: string | null;
  lines: CreatePurchaseBillLineRequest[];
}

export interface PostPurchaseBillRequest {
  payableAccountCode?: string | null;
  taxAccountCode?: string | null;
  postingDate?: string | null;
  notes?: string | null;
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

export function getPurchaseBills(
  params: PurchaseBillListParams = {},
  signal?: AbortSignal
): Promise<PagedResult<PurchaseBillSummaryDto>> {
  const query = buildQuery({
    supplierId: params.supplierId,
    purchaseOrderId: params.purchaseOrderId,
    status: params.status,
    search: params.search?.trim() || undefined,
    page: params.page ?? 1,
    pageSize: params.pageSize ?? 20
  });
  return httpClient.request<PagedResult<PurchaseBillSummaryDto>>(
    `/api/purchasing/bills?${query}`,
    { signal }
  );
}

export function getPurchaseBillById(
  id: string,
  signal?: AbortSignal
): Promise<PurchaseBillDetailDto> {
  return httpClient.request<PurchaseBillDetailDto>(
    `/api/purchasing/bills/${encodeURIComponent(id)}`,
    { signal }
  );
}

export function createPurchaseBillFromOrder(
  purchaseOrderId: string,
  req: CreatePurchaseBillRequest
): Promise<PurchaseBillDetailDto> {
  return httpClient.request<PurchaseBillDetailDto>(
    `/api/purchasing/orders/${encodeURIComponent(purchaseOrderId)}/bills`,
    {
      method: 'POST',
      body: JSON.stringify(req)
    }
  );
}

export function submitPurchaseBill(id: string): Promise<PurchaseBillDetailDto> {
  return httpClient.request<PurchaseBillDetailDto>(
    `/api/purchasing/bills/${encodeURIComponent(id)}/submit`,
    { method: 'POST' }
  );
}

export function postPurchaseBill(
  id: string,
  req: PostPurchaseBillRequest,
  idempotencyKey: string
): Promise<PurchaseBillDetailDto> {
  return httpClient.request<PurchaseBillDetailDto>(
    `/api/purchasing/bills/${encodeURIComponent(id)}/post`,
    {
      method: 'POST',
      headers: {
        'Idempotency-Key': idempotencyKey
      },
      body: JSON.stringify(req)
    }
  );
}

export function cancelPurchaseBill(id: string): Promise<PurchaseBillDetailDto> {
  return httpClient.request<PurchaseBillDetailDto>(
    `/api/purchasing/bills/${encodeURIComponent(id)}/cancel`,
    { method: 'POST' }
  );
}
