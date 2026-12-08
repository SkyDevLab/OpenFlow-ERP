import { useQuery } from '@tanstack/react-query';
import {
  getProductMovements,
  getProductValuation,
  getProductValuationEntries,
  ProductHistoryQueryParams
} from '../../../api/inventoryValuationApi';

export function useProductValuation(productId: string | undefined) {
  return useQuery({
    queryKey: ['inventory', 'product-valuation', productId],
    queryFn: ({ signal }) => getProductValuation(productId!, signal),
    enabled: Boolean(productId)
  });
}

export function useProductValuationEntries(
  productId: string | undefined,
  params: ProductHistoryQueryParams
) {
  return useQuery({
    queryKey: [
      'inventory',
      'product-valuation-entries',
      productId,
      params.warehouseId ?? null,
      params.page ?? 1,
      params.pageSize ?? 20
    ],
    queryFn: ({ signal }) => getProductValuationEntries(productId!, params, signal),
    enabled: Boolean(productId)
  });
}

export function useProductMovements(
  productId: string | undefined,
  params: ProductHistoryQueryParams
) {
  return useQuery({
    queryKey: [
      'inventory',
      'product-movements',
      productId,
      params.warehouseId ?? null,
      params.page ?? 1,
      params.pageSize ?? 20
    ],
    queryFn: ({ signal }) => getProductMovements(productId!, params, signal),
    enabled: Boolean(productId)
  });
}
