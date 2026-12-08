import { httpClient } from './httpClient';
import { PagedResult } from './inventoryTypes';

export interface CustomerDto {
  id: string;
  code: string;
  name: string;
  email: string | null;
  phone: string | null;
  taxId: string | null;
  billingAddress: string | null;
  shippingAddress: string | null;
  paymentTermsDays: number;
  notes: string | null;
  isActive: boolean;
  createdAtUtc: string;
  updatedAtUtc: string | null;
}

export interface CreateCustomerRequest {
  code: string;
  name: string;
  email: string | null;
  phone: string | null;
  taxId: string | null;
  billingAddress: string | null;
  shippingAddress: string | null;
  paymentTermsDays: number;
  notes: string | null;
}

export interface UpdateCustomerRequest {
  code: string;
  name: string;
  email: string | null;
  phone: string | null;
  taxId: string | null;
  billingAddress: string | null;
  shippingAddress: string | null;
  paymentTermsDays: number;
  notes: string | null;
}

export interface SalesDocumentLineRequest {
  productId: string;
  quantity: number;
  unitPrice: number;
  taxRatePercent: number;
  notes: string | null;
}

export interface SalesQuotationLineDto {
  id: string;
  lineNumber: number;
  productId: string;
  productSku: string;
  productName: string;
  unitAbbreviation: string;
  quantity: number;
  unitPrice: number;
  taxRatePercent: number;
  lineSubtotal: number;
  taxAmount: number;
  lineTotal: number;
  notes: string | null;
}

export interface SalesQuotationSummaryDto {
  id: string;
  quotationNumber: string;
  customerId: string;
  customerName: string;
  quotationDate: string;
  validUntil: string | null;
  currencyCode: string;
  status: string;
  subtotal: number;
  taxTotal: number;
  grandTotal: number;
  convertedSalesOrderId: string | null;
  createdAtUtc: string;
}

export interface SalesQuotationDetailDto {
  id: string;
  quotationNumber: string;
  customerId: string;
  customerName: string;
  quotationDate: string;
  validUntil: string | null;
  currencyCode: string;
  status: string;
  subtotal: number;
  taxTotal: number;
  grandTotal: number;
  notes: string | null;
  convertedSalesOrderId: string | null;
  sentAtUtc: string | null;
  convertedAtUtc: string | null;
  cancelledAtUtc: string | null;
  createdAtUtc: string;
  updatedAtUtc: string | null;
  lines: SalesQuotationLineDto[];
}

export interface CreateQuotationRequest {
  customerId: string;
  quotationDate: string;
  validUntil: string | null;
  currencyCode: string | null;
  notes: string | null;
  lines: SalesDocumentLineRequest[];
}

export interface UpdateQuotationRequest {
  customerId: string;
  quotationDate: string;
  validUntil: string | null;
  currencyCode: string | null;
  notes: string | null;
  lines: SalesDocumentLineRequest[];
}

export interface SalesOrderLineDto {
  id: string;
  lineNumber: number;
  productId: string;
  productSku: string;
  productName: string;
  unitAbbreviation: string;
  quantityOrdered: number;
  quantityDelivered: number;
  remainingQuantity: number;
  unitPrice: number;
  taxRatePercent: number;
  lineSubtotal: number;
  taxAmount: number;
  lineTotal: number;
  notes: string | null;
}

export interface SalesDeliveryNoteLineDto {
  id: string;
  salesOrderLineId: string;
  productId: string;
  quantityDelivered: number;
  inventoryMovementId: string;
  unitCost: number | null;
  totalCogs: number | null;
}

export interface SalesDeliveryNoteDto {
  id: string;
  deliveryNumber: string;
  salesOrderId: string;
  warehouseId: string;
  storageLocationId: string | null;
  deliveredAtUtc: string;
  referenceNumber: string | null;
  notes: string | null;
  lines: SalesDeliveryNoteLineDto[];
}

export interface SalesOrderSummaryDto {
  id: string;
  orderNumber: string;
  customerId: string;
  customerName: string;
  sourceQuotationId: string | null;
  orderDate: string;
  expectedDeliveryDate: string | null;
  currencyCode: string;
  status: string;
  subtotal: number;
  taxTotal: number;
  grandTotal: number;
  createdAtUtc: string;
}

export interface SalesOrderDetailDto {
  id: string;
  orderNumber: string;
  customerId: string;
  customerName: string;
  sourceQuotationId: string | null;
  orderDate: string;
  expectedDeliveryDate: string | null;
  currencyCode: string;
  status: string;
  subtotal: number;
  taxTotal: number;
  grandTotal: number;
  notes: string | null;
  confirmedAtUtc: string | null;
  deliveredAtUtc: string | null;
  cancelledAtUtc: string | null;
  createdAtUtc: string;
  updatedAtUtc: string | null;
  lines: SalesOrderLineDto[];
  deliveries: SalesDeliveryNoteDto[];
}

export interface CreateSalesOrderRequest {
  customerId: string;
  orderDate: string;
  expectedDeliveryDate: string | null;
  currencyCode: string | null;
  notes: string | null;
  lines: SalesDocumentLineRequest[];
}

export interface UpdateSalesOrderRequest {
  customerId: string;
  orderDate: string;
  expectedDeliveryDate: string | null;
  currencyCode: string | null;
  notes: string | null;
  lines: SalesDocumentLineRequest[];
}

export interface RecordDeliveryLineRequest {
  salesOrderLineId: string;
  quantity: number;
}

export interface RecordDeliveryRequest {
  warehouseId: string;
  storageLocationId: string | null;
  referenceNumber: string | null;
  notes: string | null;
  idempotencyKey?: string | null;
  lines: RecordDeliveryLineRequest[];
}

export interface CustomerListParams {
  search?: string;
  isActive?: boolean;
  page?: number;
  pageSize?: number;
}

export interface QuotationListParams {
  customerId?: string;
  status?: string;
  search?: string;
  page?: number;
  pageSize?: number;
}

export interface SalesOrderListParams {
  customerId?: string;
  status?: string;
  search?: string;
  page?: number;
  pageSize?: number;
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

export function getCustomers(
  params: CustomerListParams = {},
  signal?: AbortSignal
): Promise<PagedResult<CustomerDto>> {
  const query = buildQuery({
    search: params.search?.trim() || undefined,
    isActive: params.isActive,
    page: params.page ?? 1,
    pageSize: params.pageSize ?? 20
  });
  return httpClient.request<PagedResult<CustomerDto>>(`/api/sales/customers?${query}`, { signal });
}

export function getCustomerById(id: string, signal?: AbortSignal): Promise<CustomerDto> {
  return httpClient.request<CustomerDto>(`/api/sales/customers/${encodeURIComponent(id)}`, { signal });
}

export function createCustomer(req: CreateCustomerRequest): Promise<CustomerDto> {
  return httpClient.request<CustomerDto>('/api/sales/customers', {
    method: 'POST',
    body: JSON.stringify(req)
  });
}

export function updateCustomer(id: string, req: UpdateCustomerRequest): Promise<CustomerDto> {
  return httpClient.request<CustomerDto>(`/api/sales/customers/${encodeURIComponent(id)}`, {
    method: 'PUT',
    body: JSON.stringify(req)
  });
}

export function deactivateCustomer(id: string): Promise<void> {
  return httpClient.request<void>(`/api/sales/customers/${encodeURIComponent(id)}/deactivate`, {
    method: 'POST'
  });
}

export function activateCustomer(id: string): Promise<void> {
  return httpClient.request<void>(`/api/sales/customers/${encodeURIComponent(id)}/activate`, {
    method: 'POST'
  });
}

export function getQuotations(
  params: QuotationListParams = {},
  signal?: AbortSignal
): Promise<PagedResult<SalesQuotationSummaryDto>> {
  const query = buildQuery({
    customerId: params.customerId,
    status: params.status,
    search: params.search?.trim() || undefined,
    page: params.page ?? 1,
    pageSize: params.pageSize ?? 20
  });
  return httpClient.request<PagedResult<SalesQuotationSummaryDto>>(`/api/sales/quotations?${query}`, {
    signal
  });
}

export function getQuotationById(id: string, signal?: AbortSignal): Promise<SalesQuotationDetailDto> {
  return httpClient.request<SalesQuotationDetailDto>(
    `/api/sales/quotations/${encodeURIComponent(id)}`,
    { signal }
  );
}

export function createQuotation(req: CreateQuotationRequest): Promise<SalesQuotationDetailDto> {
  return httpClient.request<SalesQuotationDetailDto>('/api/sales/quotations', {
    method: 'POST',
    body: JSON.stringify(req)
  });
}

export function updateQuotation(
  id: string,
  req: UpdateQuotationRequest
): Promise<SalesQuotationDetailDto> {
  return httpClient.request<SalesQuotationDetailDto>(
    `/api/sales/quotations/${encodeURIComponent(id)}`,
    {
      method: 'PUT',
      body: JSON.stringify(req)
    }
  );
}

export function sendQuotation(id: string): Promise<SalesQuotationDetailDto> {
  return httpClient.request<SalesQuotationDetailDto>(
    `/api/sales/quotations/${encodeURIComponent(id)}/send`,
    { method: 'POST' }
  );
}

export function cancelQuotation(id: string): Promise<SalesQuotationDetailDto> {
  return httpClient.request<SalesQuotationDetailDto>(
    `/api/sales/quotations/${encodeURIComponent(id)}/cancel`,
    { method: 'POST' }
  );
}

export function convertQuotationToOrder(id: string): Promise<SalesOrderDetailDto> {
  return httpClient.request<SalesOrderDetailDto>(
    `/api/sales/quotations/${encodeURIComponent(id)}/convert`,
    { method: 'POST' }
  );
}

export function getSalesOrders(
  params: SalesOrderListParams = {},
  signal?: AbortSignal
): Promise<PagedResult<SalesOrderSummaryDto>> {
  const query = buildQuery({
    customerId: params.customerId,
    status: params.status,
    search: params.search?.trim() || undefined,
    page: params.page ?? 1,
    pageSize: params.pageSize ?? 20
  });
  return httpClient.request<PagedResult<SalesOrderSummaryDto>>(`/api/sales/orders?${query}`, {
    signal
  });
}

export function getSalesOrderById(id: string, signal?: AbortSignal): Promise<SalesOrderDetailDto> {
  return httpClient.request<SalesOrderDetailDto>(
    `/api/sales/orders/${encodeURIComponent(id)}`,
    { signal }
  );
}

export function createSalesOrder(req: CreateSalesOrderRequest): Promise<SalesOrderDetailDto> {
  return httpClient.request<SalesOrderDetailDto>('/api/sales/orders', {
    method: 'POST',
    body: JSON.stringify(req)
  });
}

export function updateSalesOrder(
  id: string,
  req: UpdateSalesOrderRequest
): Promise<SalesOrderDetailDto> {
  return httpClient.request<SalesOrderDetailDto>(
    `/api/sales/orders/${encodeURIComponent(id)}`,
    {
      method: 'PUT',
      body: JSON.stringify(req)
    }
  );
}

export function confirmSalesOrder(id: string): Promise<SalesOrderDetailDto> {
  return httpClient.request<SalesOrderDetailDto>(
    `/api/sales/orders/${encodeURIComponent(id)}/confirm`,
    { method: 'POST' }
  );
}

export function cancelSalesOrder(id: string): Promise<SalesOrderDetailDto> {
  return httpClient.request<SalesOrderDetailDto>(
    `/api/sales/orders/${encodeURIComponent(id)}/cancel`,
    { method: 'POST' }
  );
}

export function recordSalesOrderDelivery(
  id: string,
  req: RecordDeliveryRequest
): Promise<SalesOrderDetailDto> {
  return httpClient.request<SalesOrderDetailDto>(
    `/api/sales/orders/${encodeURIComponent(id)}/deliver`,
    {
      method: 'POST',
      headers: { 'Idempotency-Key': req.idempotencyKey ?? crypto.randomUUID() },
      body: JSON.stringify(req)
    }
  );
}
