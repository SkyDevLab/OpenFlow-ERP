import { keepPreviousData, useQuery } from '@tanstack/react-query';
import {
  getDashboard,
  getValuedStock,
  getWarehouses,
  type ValuedStockQueryParams
} from '../../../api/inventoryDashboardApi';

export const inventoryDashboardKeys = {
  all: ['inventory', 'dashboard'] as const,
  valuedStock: (params: ValuedStockQueryParams) => ['inventory', 'valued-stock', params] as const,
  activeWarehouses: ['inventory', 'warehouses', 'active'] as const
};

export function useInventoryDashboardQuery() {
  return useQuery({
    queryKey: inventoryDashboardKeys.all,
    queryFn: ({ signal }) => getDashboard(signal)
  });
}

export function useValuedStockQuery(params: ValuedStockQueryParams) {
  return useQuery({
    queryKey: inventoryDashboardKeys.valuedStock(params),
    queryFn: ({ signal }) => getValuedStock(params, signal),
    placeholderData: keepPreviousData
  });
}

export function useActiveWarehousesQuery() {
  return useQuery({
    queryKey: inventoryDashboardKeys.activeWarehouses,
    queryFn: ({ signal }) => getWarehouses(signal)
  });
}
