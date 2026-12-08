import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  getLocationsByWarehouse,
  getProducts,
  getWarehouses,
  recordAdjustment,
  recordIssue,
  recordOpeningStock,
  recordReceipt
} from '../../../api/inventoryOperationsApi';
import {
  StockAdjustmentRequest,
  StockChangeRequest,
  StockOperationResult
} from '../../../api/inventoryTypes';

export function useActiveProducts(search?: string) {
  return useQuery({
    queryKey: ['inventory', 'operations', 'products', search ?? ''],
    queryFn: ({ signal }) => getProducts(search, signal)
  });
}

export function useActiveWarehouses() {
  return useQuery({
    queryKey: ['inventory', 'operations', 'warehouses'],
    queryFn: ({ signal }) => getWarehouses(signal)
  });
}

export function useWarehouseLocations(warehouseId: string | null | undefined) {
  return useQuery({
    queryKey: ['inventory', 'operations', 'locations', warehouseId ?? ''],
    queryFn: ({ signal }) => getLocationsByWarehouse(warehouseId!, signal),
    enabled: Boolean(warehouseId)
  });
}

function useStockMutation<TRequest>(
  mutationFn: (request: TRequest) => Promise<StockOperationResult>
) {
  const queryClient = useQueryClient();

  return useMutation<StockOperationResult, Error, TRequest>({
    mutationFn,
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['inventory'] });
    }
  });
}

export function useRecordOpeningStock() {
  return useStockMutation<StockChangeRequest>(recordOpeningStock);
}

export function useRecordReceipt() {
  return useStockMutation<StockChangeRequest>(recordReceipt);
}

export function useRecordIssue() {
  return useStockMutation<StockChangeRequest>(recordIssue);
}

export function useRecordAdjustment() {
  return useStockMutation<StockAdjustmentRequest>(recordAdjustment);
}
