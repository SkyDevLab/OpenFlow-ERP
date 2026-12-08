import { httpClient } from './httpClient';
import {
  InventoryValuationEntryDto,
  PagedResult,
  ProductValuationDetailDto,
  StockMovementDto
} from './inventoryTypes';

export interface ProductHistoryQueryParams {
  warehouseId?: string;
  page?: number;
  pageSize?: number;
}

export function getProductValuation(
  productId: string,
  signal?: AbortSignal
): Promise<ProductValuationDetailDto> {
  return httpClient.request<ProductValuationDetailDto>(
    `/api/inventory/products/${encodeURIComponent(productId)}/valuation`,
    { signal }
  );
}

export function getProductValuationEntries(
  productId: string,
  params: ProductHistoryQueryParams = {},
  signal?: AbortSignal
): Promise<PagedResult<InventoryValuationEntryDto>> {
  const search = new URLSearchParams({
    page: String(params.page ?? 1),
    pageSize: String(params.pageSize ?? 20)
  });

  if (params.warehouseId) {
    search.set('warehouseId', params.warehouseId);
  }

  return httpClient.request<PagedResult<InventoryValuationEntryDto>>(
    `/api/inventory/products/${encodeURIComponent(productId)}/valuation-entries?${search.toString()}`,
    { signal }
  );
}

export function getProductMovements(
  productId: string,
  params: ProductHistoryQueryParams = {},
  signal?: AbortSignal
): Promise<PagedResult<StockMovementDto>> {
  const search = new URLSearchParams({
    productId,
    page: String(params.page ?? 1),
    pageSize: String(params.pageSize ?? 20)
  });

  if (params.warehouseId) {
    search.set('warehouseId', params.warehouseId);
  }

  return httpClient.request<PagedResult<StockMovementDto>>(
    `/api/inventory/movements?${search.toString()}`,
    { signal }
  );
}
