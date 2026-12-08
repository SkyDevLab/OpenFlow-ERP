import { httpClient } from './httpClient';
import type {
  DetailedStockMovementDto,
  DetailedStockReconciliationItemDto,
  PagedResult,
  ProductDto,
  StockMovementType,
  StorageLocationDto,
  WarehouseDto
} from './inventoryTypes';

export interface DetailedMovementsQueryParams {
  productId?: string;
  warehouseId?: string;
  locationId?: string;
  movementType?: StockMovementType;
  fromUtc?: string;
  toUtc?: string;
  page: number;
  pageSize: number;
}

export function getDetailedMovements(
  params: DetailedMovementsQueryParams,
  signal?: AbortSignal
): Promise<PagedResult<DetailedStockMovementDto>> {
  const query = new URLSearchParams();

  if (params.productId?.trim()) {
    query.set('productId', params.productId.trim());
  }
  if (params.warehouseId?.trim()) {
    query.set('warehouseId', params.warehouseId.trim());
  }
  if (params.locationId?.trim()) {
    query.set('locationId', params.locationId.trim());
  }
  if (params.movementType !== undefined) {
    query.set('movementType', String(params.movementType));
  }
  if (params.fromUtc?.trim()) {
    query.set('fromUtc', params.fromUtc.trim());
  }
  if (params.toUtc?.trim()) {
    query.set('toUtc', params.toUtc.trim());
  }

  query.set('page', String(params.page));
  query.set('pageSize', String(params.pageSize));

  return httpClient.request<PagedResult<DetailedStockMovementDto>>(
    `/api/inventory/movements/detailed?${query.toString()}`,
    { signal }
  );
}

export function getDetailedReconciliation(
  productId?: string,
  signal?: AbortSignal
): Promise<DetailedStockReconciliationItemDto[]> {
  const query = new URLSearchParams();
  if (productId?.trim()) {
    query.set('productId', productId.trim());
  }
  const suffix = query.toString() ? `?${query.toString()}` : '';
  return httpClient.request<DetailedStockReconciliationItemDto[]>(
    `/api/inventory/stock/reconciliation/detailed${suffix}`,
    { signal }
  );
}

export function getMovementFilterProducts(signal?: AbortSignal): Promise<PagedResult<ProductDto>> {
  return httpClient.request<PagedResult<ProductDto>>('/api/catalog/products?page=1&pageSize=200', {
    signal
  });
}

export function getMovementFilterWarehouses(
  signal?: AbortSignal
): Promise<PagedResult<WarehouseDto>> {
  return httpClient.request<PagedResult<WarehouseDto>>(
    '/api/inventory/warehouses?page=1&pageSize=100',
    { signal }
  );
}

export function getMovementFilterLocations(
  warehouseId: string,
  signal?: AbortSignal
): Promise<PagedResult<StorageLocationDto>> {
  return httpClient.request<PagedResult<StorageLocationDto>>(
    `/api/inventory/warehouses/${warehouseId}/locations?page=1&pageSize=100`,
    { signal }
  );
}
