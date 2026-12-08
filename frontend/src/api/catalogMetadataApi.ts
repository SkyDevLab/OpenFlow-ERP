import {
  CategoryDto,
  CreateCategoryRequest,
  CreateUnitOfMeasureRequest,
  UnitOfMeasureDto,
  UpdateCategoryRequest,
  UpdateUnitOfMeasureRequest
} from './catalogTypes';
import { httpClient } from './httpClient';
import { PagedResult } from './inventoryTypes';

export interface CatalogListParams {
  isActive?: boolean;
  page?: number;
  pageSize?: number;
}

function buildPagedQuery(params: CatalogListParams): string {
  const searchParams = new URLSearchParams({
    page: String(params.page ?? 1),
    pageSize: String(params.pageSize ?? 20)
  });

  if (params.isActive !== undefined) {
    searchParams.set('isActive', String(params.isActive));
  }

  return searchParams.toString();
}

export function getCategories(
  params: CatalogListParams = {},
  signal?: AbortSignal
): Promise<PagedResult<CategoryDto>> {
  const query = buildPagedQuery(params);
  return httpClient.request<PagedResult<CategoryDto>>(`/api/catalog/categories?${query}`, {
    signal
  });
}

export function createCategory(req: CreateCategoryRequest): Promise<CategoryDto> {
  return httpClient.request<CategoryDto>('/api/catalog/categories', {
    method: 'POST',
    body: JSON.stringify(req)
  });
}

export function updateCategory(id: string, req: UpdateCategoryRequest): Promise<CategoryDto> {
  return httpClient.request<CategoryDto>(`/api/catalog/categories/${encodeURIComponent(id)}`, {
    method: 'PUT',
    body: JSON.stringify(req)
  });
}

export function deactivateCategory(id: string): Promise<void> {
  return httpClient.request<void>(`/api/catalog/categories/${encodeURIComponent(id)}`, {
    method: 'DELETE'
  });
}

export function getUnits(
  params: CatalogListParams = {},
  signal?: AbortSignal
): Promise<PagedResult<UnitOfMeasureDto>> {
  const query = buildPagedQuery(params);
  return httpClient.request<PagedResult<UnitOfMeasureDto>>(`/api/catalog/units?${query}`, {
    signal
  });
}

export function createUnit(req: CreateUnitOfMeasureRequest): Promise<UnitOfMeasureDto> {
  return httpClient.request<UnitOfMeasureDto>('/api/catalog/units', {
    method: 'POST',
    body: JSON.stringify(req)
  });
}

export function updateUnit(id: string, req: UpdateUnitOfMeasureRequest): Promise<UnitOfMeasureDto> {
  return httpClient.request<UnitOfMeasureDto>(`/api/catalog/units/${encodeURIComponent(id)}`, {
    method: 'PUT',
    body: JSON.stringify(req)
  });
}

export function deactivateUnit(id: string): Promise<void> {
  return httpClient.request<void>(`/api/catalog/units/${encodeURIComponent(id)}`, {
    method: 'DELETE'
  });
}
