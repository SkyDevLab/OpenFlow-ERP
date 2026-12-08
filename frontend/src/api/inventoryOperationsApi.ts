import { httpClient } from './httpClient';
import {
  PagedResult,
  ProductDto,
  StockAdjustmentRequest,
  StockChangeRequest,
  StockOperationResult,
  StorageLocationDto,
  WarehouseDto
} from './inventoryTypes';

export function getProducts(
  search?: string,
  signal?: AbortSignal
): Promise<PagedResult<ProductDto>> {
  const params = new URLSearchParams({
    isActive: 'true',
    page: '1',
    pageSize: '100'
  });

  const trimmedSearch = search?.trim();
  if (trimmedSearch) {
    params.set('search', trimmedSearch);
  }

  return httpClient.request<PagedResult<ProductDto>>(
    `/api/catalog/products?${params.toString()}`,
    { signal }
  );
}

export function getWarehouses(signal?: AbortSignal): Promise<PagedResult<WarehouseDto>> {
  return httpClient.request<PagedResult<WarehouseDto>>(
    '/api/inventory/warehouses?isActive=true&page=1&pageSize=100',
    { signal }
  );
}

export function getLocationsByWarehouse(
  warehouseId: string,
  signal?: AbortSignal
): Promise<PagedResult<StorageLocationDto>> {
  return httpClient.request<PagedResult<StorageLocationDto>>(
    `/api/inventory/warehouses/${encodeURIComponent(warehouseId)}/locations?isActive=true&page=1&pageSize=100`,
    { signal }
  );
}

export function recordOpeningStock(
  request: StockChangeRequest
): Promise<StockOperationResult> {
  return httpClient.request<StockOperationResult>('/api/inventory/opening-stock', {
    method: 'POST',
    headers: {
      'Idempotency-Key': crypto.randomUUID()
    },
    body: JSON.stringify(request)
  });
}

export function recordReceipt(
  request: StockChangeRequest
): Promise<StockOperationResult> {
  return httpClient.request<StockOperationResult>('/api/inventory/receipts', {
    method: 'POST',
    headers: {
      'Idempotency-Key': crypto.randomUUID()
    },
    body: JSON.stringify(request)
  });
}

export function recordIssue(
  request: StockChangeRequest
): Promise<StockOperationResult> {
  return httpClient.request<StockOperationResult>('/api/inventory/issues', {
    method: 'POST',
    headers: {
      'Idempotency-Key': crypto.randomUUID()
    },
    body: JSON.stringify(request)
  });
}

export function recordAdjustment(
  request: StockAdjustmentRequest
): Promise<StockOperationResult> {
  return httpClient.request<StockOperationResult>('/api/inventory/adjustments', {
    method: 'POST',
    headers: {
      'Idempotency-Key': crypto.randomUUID()
    },
    body: JSON.stringify(request)
  });
}
