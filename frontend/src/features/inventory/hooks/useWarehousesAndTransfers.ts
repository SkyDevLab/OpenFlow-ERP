import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  CreateStorageLocationRequest,
  CreateWarehouseRequest,
  PagedResult,
  ReverseTransferRequest,
  StockMovementDto,
  StockMovementType,
  TransferStockRequest,
  UpdateStorageLocationRequest,
  UpdateWarehouseRequest
} from '../../../api/inventoryTypes';
import {
  createLocation,
  createWarehouse,
  deactivateLocation,
  deactivateWarehouse,
  getLocations,
  getMovements,
  getProducts,
  getValuedStockByProduct,
  getWarehouseById,
  getWarehouses,
  reverseTransfer,
  StorageLocationListParams,
  transferStock,
  updateLocation,
  updateWarehouse,
  WarehouseListParams
} from '../../../api/inventoryWarehouseApi';

export const inventoryWarehouseKeys = {
  all: ['inventory-warehouses'] as const,
  warehouses: (params: WarehouseListParams) =>
    ['inventory-warehouses', 'list', params] as const,
  warehouseDetail: (warehouseId: string) =>
    ['inventory-warehouses', 'detail', warehouseId] as const,
  locations: (warehouseId: string, params: StorageLocationListParams) =>
    ['inventory-warehouses', 'locations', warehouseId, params] as const,
  activeProducts: ['inventory-warehouses', 'active-products'] as const,
  productValuation: (productId: string) =>
    ['inventory-warehouses', 'product-valuation', productId] as const,
  transferMovements: (params: {
    filter: 'all' | StockMovementType.TransferOut | StockMovementType.TransferIn;
    page: number;
    pageSize: number;
  }) => ['inventory-warehouses', 'transfer-movements', params] as const
};

export function useWarehousesQuery(params: WarehouseListParams) {
  return useQuery({
    queryKey: inventoryWarehouseKeys.warehouses(params),
    queryFn: ({ signal }) => getWarehouses(params, signal)
  });
}

export function useWarehouseDetailQuery(warehouseId: string | undefined) {
  return useQuery({
    queryKey: inventoryWarehouseKeys.warehouseDetail(warehouseId ?? ''),
    queryFn: ({ signal }) => getWarehouseById(warehouseId!, signal),
    enabled: Boolean(warehouseId)
  });
}

export function useCreateWarehouseMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: CreateWarehouseRequest) => createWarehouse(req),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: inventoryWarehouseKeys.all });
    }
  });
}

export function useUpdateWarehouseMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, req }: { id: string; req: UpdateWarehouseRequest }) =>
      updateWarehouse(id, req),
    onSuccess: (_data, variables) => {
      void queryClient.invalidateQueries({ queryKey: inventoryWarehouseKeys.all });
      void queryClient.invalidateQueries({
        queryKey: inventoryWarehouseKeys.warehouseDetail(variables.id)
      });
    }
  });
}

export function useDeactivateWarehouseMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => deactivateWarehouse(id),
    onSuccess: (_data, id) => {
      void queryClient.invalidateQueries({ queryKey: inventoryWarehouseKeys.all });
      void queryClient.invalidateQueries({
        queryKey: inventoryWarehouseKeys.warehouseDetail(id)
      });
    }
  });
}

export function useStorageLocationsQuery(
  warehouseId: string | undefined,
  params: StorageLocationListParams
) {
  return useQuery({
    queryKey: inventoryWarehouseKeys.locations(warehouseId ?? '', params),
    queryFn: ({ signal }) => getLocations(warehouseId!, params, signal),
    enabled: Boolean(warehouseId)
  });
}

export function useCreateLocationMutation(warehouseId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: CreateStorageLocationRequest) => createLocation(warehouseId, req),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: ['inventory-warehouses', 'locations', warehouseId]
      });
    }
  });
}

export function useUpdateLocationMutation(warehouseId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, req }: { id: string; req: UpdateStorageLocationRequest }) =>
      updateLocation(id, req),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: ['inventory-warehouses', 'locations', warehouseId]
      });
    }
  });
}

export function useDeactivateLocationMutation(warehouseId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => deactivateLocation(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: ['inventory-warehouses', 'locations', warehouseId]
      });
    }
  });
}

export function useActiveProductsQuery() {
  return useQuery({
    queryKey: inventoryWarehouseKeys.activeProducts,
    queryFn: ({ signal }) => getProducts(signal)
  });
}

export function useProductValuationQuery(productId: string | undefined) {
  return useQuery({
    queryKey: inventoryWarehouseKeys.productValuation(productId ?? ''),
    queryFn: ({ signal }) => getValuedStockByProduct(productId!, signal),
    enabled: Boolean(productId)
  });
}

export function useTransferStockMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: TransferStockRequest) => transferStock(req),
    onSuccess: (_data, variables) => {
      void queryClient.invalidateQueries({
        queryKey: inventoryWarehouseKeys.productValuation(variables.productId)
      });
      void queryClient.invalidateQueries({
        queryKey: ['inventory-warehouses', 'transfer-movements']
      });
    }
  });
}

export function useReverseTransferMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      transferGroupId,
      req
    }: {
      transferGroupId: string;
      req: ReverseTransferRequest;
    }) => reverseTransfer(transferGroupId, req),
    onSuccess: (result) => {
      void queryClient.invalidateQueries({
        queryKey: inventoryWarehouseKeys.productValuation(result.productId)
      });
      void queryClient.invalidateQueries({
        queryKey: ['inventory-warehouses', 'transfer-movements']
      });
    }
  });
}

export function useTransferMovementsQuery(params: {
  filter: 'all' | StockMovementType.TransferOut | StockMovementType.TransferIn;
  page: number;
  pageSize: number;
}) {
  return useQuery({
    queryKey: inventoryWarehouseKeys.transferMovements(params),
    queryFn: async ({ signal }): Promise<PagedResult<StockMovementDto>> => {
      if (params.filter !== 'all') {
        return getMovements(
          {
            movementType: params.filter,
            page: params.page,
            pageSize: params.pageSize
          },
          signal
        );
      }

      // Fetch both TransferOut and TransferIn so non-transfer movements are excluded
      const halfPageSize = Math.max(1, Math.ceil(params.pageSize / 2));
      const [outResult, inResult] = await Promise.all([
        getMovements(
          {
            movementType: StockMovementType.TransferOut,
            page: params.page,
            pageSize: halfPageSize
          },
          signal
        ),
        getMovements(
          {
            movementType: StockMovementType.TransferIn,
            page: params.page,
            pageSize: halfPageSize
          },
          signal
        )
      ]);

      const merged = [...outResult.items, ...inResult.items].sort(
        (a, b) => new Date(b.occurredAtUtc).getTime() - new Date(a.occurredAtUtc).getTime()
      );

      return {
        items: merged,
        page: params.page,
        pageSize: params.pageSize,
        totalCount: outResult.totalCount + inResult.totalCount
      };
    }
  });
}
