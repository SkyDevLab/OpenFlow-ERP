import { httpClient } from './httpClient';
import {
  CatalogProductDto,
  CategoryDto,
  CreateProductRequest,
  UnitOfMeasureDto,
  UpdateProductRequest
} from './catalogTypes';
import { PagedResult, ProductValuationDetailDto } from './inventoryTypes';

export interface CatalogProductListParams {
  search?: string;
  categoryId?: string;
  isActive?: boolean;
  page?: number;
  pageSize?: number;
}

function buildProductListQuery(params: CatalogProductListParams = {}): string {
  const searchParams = new URLSearchParams({
    page: String(params.page ?? 1),
    pageSize: String(params.pageSize ?? 20)
  });

  const trimmedSearch = params.search?.trim();
  if (trimmedSearch) {
    searchParams.set('search', trimmedSearch);
  }

  if (params.categoryId) {
    searchParams.set('categoryId', params.categoryId);
  }

  if (params.isActive !== undefined) {
    searchParams.set('isActive', String(params.isActive));
  }

  return searchParams.toString();
}

export function getCatalogProducts(
  params: CatalogProductListParams = {},
  signal?: AbortSignal
): Promise<PagedResult<CatalogProductDto>> {
  const query = buildProductListQuery(params);
  return httpClient.request<PagedResult<CatalogProductDto>>(
    `/api/catalog/products?${query}`,
    { signal }
  );
}

export function getCatalogProductById(
  id: string,
  signal?: AbortSignal
): Promise<CatalogProductDto> {
  return httpClient.request<CatalogProductDto>(
    `/api/catalog/products/${encodeURIComponent(id)}`,
    { signal }
  );
}

export function createCatalogProduct(
  req: CreateProductRequest
): Promise<CatalogProductDto> {
  return httpClient.request<CatalogProductDto>('/api/catalog/products', {
    method: 'POST',
    body: JSON.stringify(req)
  });
}

export function updateCatalogProduct(
  id: string,
  req: UpdateProductRequest
): Promise<CatalogProductDto> {
  return httpClient.request<CatalogProductDto>(
    `/api/catalog/products/${encodeURIComponent(id)}`,
    {
      method: 'PUT',
      body: JSON.stringify(req)
    }
  );
}

export function deactivateCatalogProduct(id: string): Promise<void> {
  return httpClient.request<void>(
    `/api/catalog/products/${encodeURIComponent(id)}`,
    {
      method: 'DELETE'
    }
  );
}

export function getActiveCatalogCategories(
  signal?: AbortSignal
): Promise<PagedResult<CategoryDto>> {
  return httpClient.request<PagedResult<CategoryDto>>(
    '/api/catalog/categories?isActive=true&page=1&pageSize=200',
    { signal }
  );
}

export function getActiveCatalogUnits(
  signal?: AbortSignal
): Promise<PagedResult<UnitOfMeasureDto>> {
  return httpClient.request<PagedResult<UnitOfMeasureDto>>(
    '/api/catalog/units?isActive=true&page=1&pageSize=200',
    { signal }
  );
}

export function getCatalogProductValuation(
  productId: string,
  signal?: AbortSignal
): Promise<ProductValuationDetailDto> {
  return httpClient.request<ProductValuationDetailDto>(
    `/api/inventory/products/${encodeURIComponent(productId)}/valuation`,
    { signal }
  );
}
