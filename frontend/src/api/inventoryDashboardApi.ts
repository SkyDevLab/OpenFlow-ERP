import { httpClient } from './httpClient';
import type {
  InventoryDashboardDto,
  PagedResult,
  ValuedStockItemDto,
  WarehouseDto
} from './inventoryTypes';

export interface ValuedStockQueryParams {
  search?: string;
  warehouseId?: string;
  locationId?: string;
  page: number;
  pageSize: number;
}

export function getDashboard(signal?: AbortSignal): Promise<InventoryDashboardDto> {
  return httpClient.request<InventoryDashboardDto>('/api/inventory/dashboard', { signal });
}

export function getValuedStock(
  params: ValuedStockQueryParams,
  signal?: AbortSignal
): Promise<PagedResult<ValuedStockItemDto>> {
  const query = new URLSearchParams();

  if (params.search?.trim()) {
    query.set('search', params.search.trim());
  }
  if (params.warehouseId?.trim()) {
    query.set('warehouseId', params.warehouseId.trim());
  }
  if (params.locationId?.trim()) {
    query.set('locationId', params.locationId.trim());
  }

  query.set('page', String(params.page));
  query.set('pageSize', String(params.pageSize));

  return httpClient.request<PagedResult<ValuedStockItemDto>>(
    `/api/inventory/stock/valued?${query.toString()}`,
    { signal }
  );
}

export function getWarehouses(signal?: AbortSignal): Promise<PagedResult<WarehouseDto>> {
  return httpClient.request<PagedResult<WarehouseDto>>(
    '/api/inventory/warehouses?isActive=true&page=1&pageSize=100',
    { signal }
  );
}
