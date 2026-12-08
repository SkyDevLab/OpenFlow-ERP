import { keepPreviousData, useQuery } from '@tanstack/react-query';
import {
  getDetailedMovements,
  getDetailedReconciliation,
  getMovementFilterLocations,
  getMovementFilterProducts,
  getMovementFilterWarehouses,
  type DetailedMovementsQueryParams
} from '../../../api/inventoryMovementsApi';

export const movementQueryKeys = {
  movements: (params: DetailedMovementsQueryParams) =>
    ['inventory', 'movements', 'detailed', params] as const,
  reconciliation: (productId?: string) =>
    ['inventory', 'reconciliation', 'detailed', productId ?? 'all'] as const,
  products: ['inventory', 'movements', 'filter-products'] as const,
  warehouses: ['inventory', 'movements', 'filter-warehouses'] as const,
  locations: (warehouseId: string) =>
    ['inventory', 'movements', 'filter-locations', warehouseId] as const
};

export function useDetailedMovementsQuery(params: DetailedMovementsQueryParams) {
  return useQuery({
    queryKey: movementQueryKeys.movements(params),
    queryFn: ({ signal }) => getDetailedMovements(params, signal),
    placeholderData: keepPreviousData
  });
}

export function useDetailedReconciliationQuery(productId?: string) {
  return useQuery({
    queryKey: movementQueryKeys.reconciliation(productId),
    queryFn: ({ signal }) => getDetailedReconciliation(productId, signal)
  });
}

export function useMovementProductsQuery() {
  return useQuery({
    queryKey: movementQueryKeys.products,
    queryFn: ({ signal }) => getMovementFilterProducts(signal)
  });
}

export function useMovementWarehousesQuery() {
  return useQuery({
    queryKey: movementQueryKeys.warehouses,
    queryFn: ({ signal }) => getMovementFilterWarehouses(signal)
  });
}

export function useWarehouseLocationsQuery(warehouseId?: string) {
  return useQuery({
    queryKey: movementQueryKeys.locations(warehouseId ?? ''),
    queryFn: ({ signal }) => getMovementFilterLocations(warehouseId!, signal),
    enabled: Boolean(warehouseId)
  });
}
