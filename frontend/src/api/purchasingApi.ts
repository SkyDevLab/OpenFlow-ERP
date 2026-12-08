import { httpClient } from './httpClient';
import { PagedResult } from './inventoryTypes';

export enum PurchaseOrderStatus {
  Draft = 1,
  Submitted = 2,
  PartiallyReceived = 3,
  Received = 4,
  Cancelled = 5
}

export function normalizePurchaseOrderStatus(status: PurchaseOrderStatus | string | number): string {
  if (typeof status === 'string') {
    const trimmed = status.trim().toLowerCase();
    if (trimmed === '1') return 'draft';
    if (trimmed === '2') return 'submitted';
    if (trimmed === '3') return 'partiallyreceived';
    if (trimmed === '4') return 'received';
    if (trimmed === '5') return 'cancelled';
    return trimmed;
  }
  switch (status) {
    case PurchaseOrderStatus.Draft:
      return 'draft';
    case PurchaseOrderStatus.Submitted:
      return 'submitted';
    case PurchaseOrderStatus.PartiallyReceived:
      return 'partiallyreceived';
    case PurchaseOrderStatus.Received:
      return 'received';
    case PurchaseOrderStatus.Cancelled:
      return 'cancelled';
    default:
      return 'draft';
  }
}

export interface SupplierDto {
  id: string;
  code: string;
  name: string;
  contactName: string | null;
  email: string | null;
  phone: string | null;
  taxId: string | null;
  address: string | null;
  paymentTermsDays: number;
  currencyCode: string;
  isActive: boolean;
  notes: string | null;
  createdAtUtc: string;
  updatedAtUtc: string | null;
}

export interface CreateSupplierRequest {
  code: string;
  name: string;
  contactName: string | null;
  email: string | null;
  phone: string | null;
  taxId: string | null;
  address: string | null;
  paymentTermsDays: number;
  currencyCode: string;
  notes: string | null;
}

export interface UpdateSupplierRequest {
  code: string;
  name: string;
  contactName: string | null;
  email: string | null;
  phone: string | null;
  taxId: string | null;
  address: string | null;
  paymentTermsDays: number;
  currencyCode: string;
  notes: string | null;
}

export interface PurchaseOrderLineInput {
  productId: string;
  orderedQuantity: number;
  unitPrice: number;
  taxRatePercent: number;
  notes: string | null;
}

export interface CreatePurchaseOrderRequest {
  supplierId: string;
  orderDate: string;
  expectedDate: string | null;
  currencyCode: string | null;
  referenceNumber: string | null;
  notes: string | null;
  lines: PurchaseOrderLineInput[];
}

export interface UpdatePurchaseOrderRequest {
  supplierId: string;
  orderDate: string;
  expectedDate: string | null;
  currencyCode: string | null;
  referenceNumber: string | null;
  notes: string | null;
  lines: PurchaseOrderLineInput[];
}

export interface PurchaseOrderLineDto {
  id: string;
  lineNumber: number;
  productId: string;
  productSku: string;
  productName: string;
  unitAbbreviation: string;
  orderedQuantity: number;
  receivedQuantity: number;
  remainingQuantity: number;
  unitPrice: number;
  taxRatePercent: number;
  lineSubtotal: number;
  taxAmount: number;
  lineTotal: number;
  notes: string | null;
}

export interface GoodsReceiptLineDto {
  id: string;
  purchaseOrderLineId: string;
  productId: string;
  productSku: string;
  productName: string;
  unitAbbreviation: string;
  quantityReceived: number;
  unitCost: number;
  inventoryMovementId: string | null;
  balanceOnHand: number | null;
  totalValueChange: number | null;
}

export interface GoodsReceiptDto {
  id: string;
  receiptNumber: string;
  purchaseOrderId: string;
  warehouseId: string;
  storageLocationId: string | null;
  receiptDate: string;
  referenceNumber: string | null;
  notes: string | null;
  receivedAtUtc: string;
  lines: GoodsReceiptLineDto[];
}

export interface PurchaseOrderSummaryDto {
  id: string;
  orderNumber: string;
  supplierId: string;
  supplierName: string;
  status: PurchaseOrderStatus | string;
  orderDate: string;
  expectedDate: string | null;
  currencyCode: string;
  referenceNumber: string | null;
  subtotal: number;
  taxTotal: number;
  grandTotal: number;
  lineCount: number;
  createdAtUtc: string;
  submittedAtUtc: string | null;
}

export interface PurchaseOrderDto {
  id: string;
  orderNumber: string;
  supplierId: string;
  supplierName: string;
  status: PurchaseOrderStatus | string;
  orderDate: string;
  expectedDate: string | null;
  currencyCode: string;
  referenceNumber: string | null;
  notes: string | null;
  subtotal: number;
  taxTotal: number;
  grandTotal: number;
  createdAtUtc: string;
  updatedAtUtc: string | null;
  submittedAtUtc: string | null;
  cancelledAtUtc: string | null;
  lines: PurchaseOrderLineDto[];
  receipts: GoodsReceiptDto[];
}

export interface ReceivePurchaseOrderLineRequest {
  purchaseOrderLineId: string;
  quantityReceived: number;
}

export interface ReceivePurchaseOrderRequest {
  warehouseId: string;
  storageLocationId: string | null;
  receiptDate: string;
  referenceNumber: string | null;
  notes: string | null;
  idempotencyKey?: string;
  lines: ReceivePurchaseOrderLineRequest[];
}

export interface SupplierListParams {
  search?: string;
  isActive?: boolean;
  page?: number;
  pageSize?: number;
}

export interface PurchaseOrderListParams {
  search?: string;
  status?: PurchaseOrderStatus;
  supplierId?: string;
  page?: number;
  pageSize?: number;
}

export function getSuppliers(
  params: SupplierListParams = {},
  signal?: AbortSignal
): Promise<PagedResult<SupplierDto>> {
  const searchParams = new URLSearchParams({
    page: String(params.page ?? 1),
    pageSize: String(params.pageSize ?? 20)
  });

  if (params.search?.trim()) {
    searchParams.set('search', params.search.trim());
  }
  if (params.isActive !== undefined) {
    searchParams.set('isActive', String(params.isActive));
  }

  return httpClient.request<PagedResult<SupplierDto>>(
    `/api/purchasing/suppliers?${searchParams.toString()}`,
    { signal }
  );
}

export function getSupplierById(id: string, signal?: AbortSignal): Promise<SupplierDto> {
  return httpClient.request<SupplierDto>(
    `/api/purchasing/suppliers/${encodeURIComponent(id)}`,
    { signal }
  );
}

export function createSupplier(req: CreateSupplierRequest): Promise<SupplierDto> {
  return httpClient.request<SupplierDto>('/api/purchasing/suppliers', {
    method: 'POST',
    body: JSON.stringify(req)
  });
}

export function updateSupplier(id: string, req: UpdateSupplierRequest): Promise<SupplierDto> {
  return httpClient.request<SupplierDto>(
    `/api/purchasing/suppliers/${encodeURIComponent(id)}`,
    {
      method: 'PUT',
      body: JSON.stringify(req)
    }
  );
}

export function deactivateSupplier(id: string): Promise<SupplierDto> {
  return httpClient.request<SupplierDto>(
    `/api/purchasing/suppliers/${encodeURIComponent(id)}/deactivate`,
    { method: 'POST' }
  );
}

export function activateSupplier(id: string): Promise<SupplierDto> {
  return httpClient.request<SupplierDto>(
    `/api/purchasing/suppliers/${encodeURIComponent(id)}/activate`,
    { method: 'POST' }
  );
}

export function getPurchaseOrders(
  params: PurchaseOrderListParams = {},
  signal?: AbortSignal
): Promise<PagedResult<PurchaseOrderSummaryDto>> {
  const searchParams = new URLSearchParams({
    page: String(params.page ?? 1),
    pageSize: String(params.pageSize ?? 20)
  });

  if (params.search?.trim()) {
    searchParams.set('search', params.search.trim());
  }
  if (params.status !== undefined) {
    searchParams.set('status', String(params.status));
  }
  if (params.supplierId) {
    searchParams.set('supplierId', params.supplierId);
  }

  return httpClient.request<PagedResult<PurchaseOrderSummaryDto>>(
    `/api/purchasing/orders?${searchParams.toString()}`,
    { signal }
  );
}

export function getPurchaseOrderById(id: string, signal?: AbortSignal): Promise<PurchaseOrderDto> {
  return httpClient.request<PurchaseOrderDto>(
    `/api/purchasing/orders/${encodeURIComponent(id)}`,
    { signal }
  );
}

export function createPurchaseOrder(req: CreatePurchaseOrderRequest): Promise<PurchaseOrderDto> {
  return httpClient.request<PurchaseOrderDto>('/api/purchasing/orders', {
    method: 'POST',
    body: JSON.stringify(req)
  });
}

export function updatePurchaseOrder(
  id: string,
  req: UpdatePurchaseOrderRequest
): Promise<PurchaseOrderDto> {
  return httpClient.request<PurchaseOrderDto>(
    `/api/purchasing/orders/${encodeURIComponent(id)}`,
    {
      method: 'PUT',
      body: JSON.stringify(req)
    }
  );
}

export function submitPurchaseOrder(id: string): Promise<PurchaseOrderDto> {
  return httpClient.request<PurchaseOrderDto>(
    `/api/purchasing/orders/${encodeURIComponent(id)}/submit`,
    { method: 'POST' }
  );
}

export function cancelPurchaseOrder(id: string): Promise<PurchaseOrderDto> {
  return httpClient.request<PurchaseOrderDto>(
    `/api/purchasing/orders/${encodeURIComponent(id)}/cancel`,
    { method: 'POST' }
  );
}

export function receivePurchaseOrder(
  id: string,
  req: ReceivePurchaseOrderRequest
): Promise<GoodsReceiptDto> {
  return httpClient.request<GoodsReceiptDto>(
    `/api/purchasing/orders/${encodeURIComponent(id)}/receive`,
    {
      method: 'POST',
      headers: { 'Idempotency-Key': req.idempotencyKey ?? crypto.randomUUID() },
      body: JSON.stringify(req)
    }
  );
}
