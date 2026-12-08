import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  CatalogProductListParams,
  createCatalogProduct,
  deactivateCatalogProduct,
  getActiveCatalogCategories,
  getActiveCatalogUnits,
  getCatalogProductById,
  getCatalogProducts,
  getCatalogProductValuation,
  updateCatalogProduct
} from '../../../api/catalogProductsApi';
import { CreateProductRequest, UpdateProductRequest } from '../../../api/catalogTypes';

export const catalogProductKeys = {
  all: ['catalog-products'] as const,
  list: (params: CatalogProductListParams) =>
    ['catalog-products', 'list', params] as const,
  detail: (productId: string) =>
    ['catalog-products', 'detail', productId] as const,
  categories: ['catalog-products', 'categories'] as const,
  units: ['catalog-products', 'units'] as const,
  valuation: (productId: string) =>
    ['catalog-products', 'valuation', productId] as const
};

export function useCatalogProductsQuery(params: CatalogProductListParams) {
  return useQuery({
    queryKey: catalogProductKeys.list(params),
    queryFn: ({ signal }) => getCatalogProducts(params, signal)
  });
}

export function useCatalogProductDetailQuery(productId: string | undefined) {
  return useQuery({
    queryKey: catalogProductKeys.detail(productId ?? ''),
    queryFn: ({ signal }) => getCatalogProductById(productId!, signal),
    enabled: Boolean(productId)
  });
}

export function useCatalogCategoriesQuery(enabled = true) {
  return useQuery({
    queryKey: catalogProductKeys.categories,
    queryFn: ({ signal }) => getActiveCatalogCategories(signal),
    enabled
  });
}

export function useCatalogUnitsQuery(enabled = true) {
  return useQuery({
    queryKey: catalogProductKeys.units,
    queryFn: ({ signal }) => getActiveCatalogUnits(signal),
    enabled
  });
}

export function useCatalogProductValuationQuery(
  productId: string | undefined,
  enabled = true
) {
  return useQuery({
    queryKey: catalogProductKeys.valuation(productId ?? ''),
    queryFn: ({ signal }) => getCatalogProductValuation(productId!, signal),
    enabled: Boolean(productId) && enabled
  });
}

export function useCreateCatalogProductMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: CreateProductRequest) => createCatalogProduct(req),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: catalogProductKeys.all });
    }
  });
}

export function useUpdateCatalogProductMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, req }: { id: string; req: UpdateProductRequest }) =>
      updateCatalogProduct(id, req),
    onSuccess: (_data, variables) => {
      void queryClient.invalidateQueries({ queryKey: catalogProductKeys.all });
      void queryClient.invalidateQueries({
        queryKey: catalogProductKeys.detail(variables.id)
      });
    }
  });
}

export function useDeactivateCatalogProductMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => deactivateCatalogProduct(id),
    onSuccess: (_data, id) => {
      void queryClient.invalidateQueries({ queryKey: catalogProductKeys.all });
      void queryClient.invalidateQueries({
        queryKey: catalogProductKeys.detail(id)
      });
    }
  });
}
