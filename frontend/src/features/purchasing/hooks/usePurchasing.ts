import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  CreatePurchaseOrderRequest,
  CreateSupplierRequest,
  PurchaseOrderListParams,
  ReceivePurchaseOrderRequest,
  SupplierListParams,
  UpdatePurchaseOrderRequest,
  UpdateSupplierRequest,
  activateSupplier,
  cancelPurchaseOrder,
  createPurchaseOrder,
  createSupplier,
  deactivateSupplier,
  getPurchaseOrderById,
  getPurchaseOrders,
  getSupplierById,
  getSuppliers,
  receivePurchaseOrder,
  submitPurchaseOrder,
  updatePurchaseOrder,
  updateSupplier
} from '../../../api/purchasingApi';

export const purchasingKeys = {
  all: ['purchasing'] as const,
  suppliers: (params: SupplierListParams) => ['purchasing', 'suppliers', params] as const,
  supplier: (id: string) => ['purchasing', 'supplier', id] as const,
  orders: (params: PurchaseOrderListParams) => ['purchasing', 'orders', params] as const,
  order: (id: string) => ['purchasing', 'order', id] as const
};

export function useSuppliersQuery(params: SupplierListParams = {}, enabled = true) {
  return useQuery({
    queryKey: purchasingKeys.suppliers(params),
    queryFn: ({ signal }) => getSuppliers(params, signal),
    enabled
  });
}

export function useSupplierQuery(id: string | undefined, enabled = true) {
  return useQuery({
    queryKey: purchasingKeys.supplier(id ?? ''),
    queryFn: ({ signal }) => getSupplierById(id!, signal),
    enabled: enabled && Boolean(id)
  });
}

export function useCreateSupplierMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: CreateSupplierRequest) => createSupplier(req),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['purchasing', 'suppliers'] });
    }
  });
}

export function useUpdateSupplierMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, req }: { id: string; req: UpdateSupplierRequest }) => updateSupplier(id, req),
    onSuccess: (data) => {
      queryClient.setQueryData(purchasingKeys.supplier(data.id), data);
      void queryClient.invalidateQueries({ queryKey: ['purchasing', 'suppliers'] });
    }
  });
}

export function useDeactivateSupplierMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => deactivateSupplier(id),
    onSuccess: (data) => {
      queryClient.setQueryData(purchasingKeys.supplier(data.id), data);
      void queryClient.invalidateQueries({ queryKey: ['purchasing', 'suppliers'] });
    }
  });
}

export function useActivateSupplierMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => activateSupplier(id),
    onSuccess: (data) => {
      queryClient.setQueryData(purchasingKeys.supplier(data.id), data);
      void queryClient.invalidateQueries({ queryKey: ['purchasing', 'suppliers'] });
    }
  });
}

export function usePurchaseOrdersQuery(params: PurchaseOrderListParams = {}, enabled = true) {
  return useQuery({
    queryKey: purchasingKeys.orders(params),
    queryFn: ({ signal }) => getPurchaseOrders(params, signal),
    enabled
  });
}

export function usePurchaseOrderQuery(id: string | undefined, enabled = true) {
  return useQuery({
    queryKey: purchasingKeys.order(id ?? ''),
    queryFn: ({ signal }) => getPurchaseOrderById(id!, signal),
    enabled: enabled && Boolean(id)
  });
}

export function useCreatePurchaseOrderMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: CreatePurchaseOrderRequest) => createPurchaseOrder(req),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['purchasing', 'orders'] });
    }
  });
}

export function useUpdatePurchaseOrderMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, req }: { id: string; req: UpdatePurchaseOrderRequest }) =>
      updatePurchaseOrder(id, req),
    onSuccess: (data) => {
      queryClient.setQueryData(purchasingKeys.order(data.id), data);
      void queryClient.invalidateQueries({ queryKey: ['purchasing', 'orders'] });
    }
  });
}

export function useSubmitPurchaseOrderMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => submitPurchaseOrder(id),
    onSuccess: (data) => {
      queryClient.setQueryData(purchasingKeys.order(data.id), data);
      void queryClient.invalidateQueries({ queryKey: ['purchasing', 'orders'] });
    }
  });
}

export function useCancelPurchaseOrderMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => cancelPurchaseOrder(id),
    onSuccess: (data) => {
      queryClient.setQueryData(purchasingKeys.order(data.id), data);
      void queryClient.invalidateQueries({ queryKey: ['purchasing', 'orders'] });
    }
  });
}

export function useReceivePurchaseOrderMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, req }: { id: string; req: ReceivePurchaseOrderRequest }) =>
      receivePurchaseOrder(id, req),
    onSuccess: (_data, variables) => {
      void queryClient.invalidateQueries({ queryKey: purchasingKeys.order(variables.id) });
      void queryClient.invalidateQueries({ queryKey: ['purchasing', 'orders'] });
      void queryClient.invalidateQueries({ queryKey: ['inventory'] });
    }
  });
}
