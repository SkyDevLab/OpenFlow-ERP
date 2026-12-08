import { httpClient } from './httpClient';
import { PagedResult } from './inventoryTypes';

export type SalesInvoiceStatus =
  | 'Draft'
  | 'Submitted'
  | 'Posted'
  | 'PartiallyPaid'
  | 'Paid'
  | 'Overdue'
  | 'Cancelled';

export function normalizeSalesInvoiceStatus(status: string | number): string {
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

export interface SalesInvoiceLineDto {
  id: string;
  lineNumber: number;
  salesOrderLineId: string | null;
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
  revenueAccountCode: string;
  revenueAccountName?: string | null;
}

export interface SalesInvoiceSummaryDto {
  id: string;
  invoiceNumber: string;
  salesOrderId: string | null;
  salesOrderNumber?: string | null;
  customerId: string;
  customerName: string;
  invoiceDate: string;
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

export interface SalesInvoiceDetailDto extends SalesInvoiceSummaryDto {
  receivableAccountCode: string | null;
  taxAccountCode: string | null;
  referenceNumber: string | null;
  notes: string | null;
  postedJournalId: string | null;
  submittedAtUtc: string | null;
  postedAtUtc: string | null;
  cancelledAtUtc: string | null;
  updatedAtUtc: string | null;
  lines: SalesInvoiceLineDto[];
}

export interface SalesInvoiceListParams {
  customerId?: string;
  salesOrderId?: string;
  status?: string;
  search?: string;
  page?: number;
  pageSize?: number;
}

export interface CreateSalesInvoiceLineRequest {
  salesOrderLineId: string;
  quantity: number;
  discountAmount: number;
  taxRatePercent: number;
  revenueAccountCode: string;
}

export interface CreateSalesInvoiceRequest {
  invoiceDate: string;
  dueDate: string;
  receivableAccountCode?: string | null;
  taxAccountCode?: string | null;
  referenceNumber?: string | null;
  notes?: string | null;
  lines: CreateSalesInvoiceLineRequest[];
}

export interface PostSalesInvoiceRequest {
  receivableAccountCode?: string | null;
  taxAccountCode?: string | null;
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

export function getSalesInvoices(
  params: SalesInvoiceListParams = {},
  signal?: AbortSignal
): Promise<PagedResult<SalesInvoiceSummaryDto>> {
  const query = buildQuery({
    customerId: params.customerId,
    salesOrderId: params.salesOrderId,
    status: params.status,
    search: params.search?.trim() || undefined,
    page: params.page ?? 1,
    pageSize: params.pageSize ?? 20
  });
  return httpClient.request<PagedResult<SalesInvoiceSummaryDto>>(`/api/sales/invoices?${query}`, {
    signal
  });
}

export function getSalesInvoiceById(
  id: string,
  signal?: AbortSignal
): Promise<SalesInvoiceDetailDto> {
  return httpClient.request<SalesInvoiceDetailDto>(
    `/api/sales/invoices/${encodeURIComponent(id)}`,
    { signal }
  );
}

export function createSalesInvoiceFromOrder(
  salesOrderId: string,
  req: CreateSalesInvoiceRequest
): Promise<SalesInvoiceDetailDto> {
  return httpClient.request<SalesInvoiceDetailDto>(
    `/api/sales/orders/${encodeURIComponent(salesOrderId)}/invoices`,
    {
      method: 'POST',
      body: JSON.stringify(req)
    }
  );
}

export function submitSalesInvoice(id: string): Promise<SalesInvoiceDetailDto> {
  return httpClient.request<SalesInvoiceDetailDto>(
    `/api/sales/invoices/${encodeURIComponent(id)}/submit`,
    { method: 'POST' }
  );
}

export function postSalesInvoice(
  id: string,
  req: PostSalesInvoiceRequest,
  idempotencyKey: string
): Promise<SalesInvoiceDetailDto> {
  return httpClient.request<SalesInvoiceDetailDto>(
    `/api/sales/invoices/${encodeURIComponent(id)}/post`,
    {
      method: 'POST',
      headers: {
        'Idempotency-Key': idempotencyKey
      },
      body: JSON.stringify(req)
    }
  );
}

export function cancelSalesInvoice(id: string): Promise<SalesInvoiceDetailDto> {
  return httpClient.request<SalesInvoiceDetailDto>(
    `/api/sales/invoices/${encodeURIComponent(id)}/cancel`,
    { method: 'POST' }
  );
}
