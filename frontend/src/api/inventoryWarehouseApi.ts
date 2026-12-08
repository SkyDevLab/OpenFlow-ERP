import { httpClient } from './httpClient';
import {
  CreateStorageLocationRequest,
  CreateWarehouseRequest,
  PagedResult,
  ProductDto,
  ProductValuationDetailDto,
  ReverseTransferRequest,
  StockMovementDto,
  StockMovementType,
  StorageLocationDto,
  TransferOperationResult,
  TransferStockRequest,
  UpdateStorageLocationRequest,
  UpdateWarehouseRequest,
  WarehouseDto
} from './inventoryTypes';

export interface WarehouseListParams {
  isActive?: boolean;
  page?: number;
  pageSize?: number;
}

export interface StorageLocationListParams {
  isActive?: boolean;
  page?: number;
  pageSize?: number;
}

export interface MovementListParams {
  movementType?: StockMovementType;
  page?: number;
  pageSize?: number;
}

function buildPagedQuery(params: {
  isActive?: boolean;
  movementType?: StockMovementType;
  page?: number;
  pageSize?: number;
}): string {
  const searchParams = new URLSearchParams({
    page: String(params.page ?? 1),
    pageSize: String(params.pageSize ?? 20)
  });

  if (params.isActive !== undefined) {
    searchParams.set('isActive', String(params.isActive));
  }

  if (params.movementType !== undefined) {
    searchParams.set('movementType', String(params.movementType));
  }

  return searchParams.toString();
}

export function getWarehouses(
  params: WarehouseListParams = {},
  signal?: AbortSignal
): Promise<PagedResult<WarehouseDto>> {
  const query = buildPagedQuery(params);
  return httpClient.request<PagedResult<WarehouseDto>>(`/api/inventory/warehouses?${query}`, {
    signal
  });
}

export function getWarehouseById(id: string, signal?: AbortSignal): Promise<WarehouseDto> {
  return httpClient.request<WarehouseDto>(`/api/inventory/warehouses/${encodeURIComponent(id)}`, {
    signal
  });
}

export function createWarehouse(req: CreateWarehouseRequest): Promise<WarehouseDto> {
  return httpClient.request<WarehouseDto>('/api/inventory/warehouses', {
    method: 'POST',
    body: JSON.stringify(req)
  });
}

export function updateWarehouse(id: string, req: UpdateWarehouseRequest): Promise<WarehouseDto> {
  return httpClient.request<WarehouseDto>(`/api/inventory/warehouses/${encodeURIComponent(id)}`, {
    method: 'PUT',
    body: JSON.stringify(req)
  });
}

export function deactivateWarehouse(id: string): Promise<void> {
  return httpClient.request<void>(`/api/inventory/warehouses/${encodeURIComponent(id)}`, {
    method: 'DELETE'
  });
}

export function getLocations(
  warehouseId: string,
  params: StorageLocationListParams = {},
  signal?: AbortSignal
): Promise<PagedResult<StorageLocationDto>> {
  const query = buildPagedQuery(params);
  return httpClient.request<PagedResult<StorageLocationDto>>(
    `/api/inventory/warehouses/${encodeURIComponent(warehouseId)}/locations?${query}`,
    { signal }
  );
}

export function createLocation(
  warehouseId: string,
  req: CreateStorageLocationRequest
): Promise<StorageLocationDto> {
  return httpClient.request<StorageLocationDto>(
    `/api/inventory/warehouses/${encodeURIComponent(warehouseId)}/locations`,
    {
      method: 'POST',
      body: JSON.stringify(req)
    }
  );
}

export function updateLocation(
  id: string,
  req: UpdateStorageLocationRequest
): Promise<StorageLocationDto> {
  return httpClient.request<StorageLocationDto>(
    `/api/inventory/locations/${encodeURIComponent(id)}`,
    {
      method: 'PUT',
      body: JSON.stringify(req)
    }
  );
}

export function deactivateLocation(id: string): Promise<void> {
  return httpClient.request<void>(`/api/inventory/locations/${encodeURIComponent(id)}`, {
    method: 'DELETE'
  });
}

export function getProducts(signal?: AbortSignal): Promise<PagedResult<ProductDto>> {
  return httpClient.request<PagedResult<ProductDto>>(
    '/api/catalog/products?isActive=true&page=1&pageSize=100',
    { signal }
  );
}

export function getValuedStockByProduct(
  productId: string,
  signal?: AbortSignal
): Promise<ProductValuationDetailDto> {
  return httpClient.request<ProductValuationDetailDto>(
    `/api/inventory/products/${encodeURIComponent(productId)}/valuation`,
    { signal }
  );
}

export function transferStock(req: TransferStockRequest): Promise<TransferOperationResult> {
  return httpClient.request<TransferOperationResult>('/api/inventory/transfers', {
    method: 'POST',
    headers: {
      'Idempotency-Key': crypto.randomUUID()
    },
    body: JSON.stringify(req)
  });
}

export function reverseTransfer(
  transferGroupId: string,
  req: ReverseTransferRequest
): Promise<TransferOperationResult> {
  return httpClient.request<TransferOperationResult>(
    `/api/inventory/transfers/${encodeURIComponent(transferGroupId)}/reverse`,
    {
      method: 'POST',
      headers: {
        'Idempotency-Key': crypto.randomUUID()
      },
      body: JSON.stringify(req)
    }
  );
}

export function getMovements(
  params: MovementListParams = {},
  signal?: AbortSignal
): Promise<PagedResult<StockMovementDto>> {
  const query = buildPagedQuery(params);
  return httpClient.request<PagedResult<StockMovementDto>>(`/api/inventory/movements?${query}`, {
    signal
  });
}
