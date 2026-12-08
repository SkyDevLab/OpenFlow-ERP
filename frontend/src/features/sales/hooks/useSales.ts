import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { getCatalogProducts } from '../../../api/catalogProductsApi';
import { getLocations, getWarehouses } from '../../../api/inventoryWarehouseApi';
import {
  activateCustomer,
  cancelQuotation,
  cancelSalesOrder,
  confirmSalesOrder,
  convertQuotationToOrder,
  createCustomer,
  CreateCustomerRequest,
  createQuotation,
  CreateQuotationRequest,
  createSalesOrder,
  CreateSalesOrderRequest,
  CustomerListParams,
  deactivateCustomer,
  getCustomerById,
  getCustomers,
  getQuotationById,
  getQuotations,
  getSalesOrderById,
  getSalesOrders,
  QuotationListParams,
  RecordDeliveryRequest,
  recordSalesOrderDelivery,
  SalesOrderListParams,
  sendQuotation,
  updateCustomer,
  UpdateCustomerRequest,
  updateQuotation,
  UpdateQuotationRequest,
  updateSalesOrder,
  UpdateSalesOrderRequest
} from '../../../api/salesApi';

export const salesKeys = {
  all: ['sales'] as const,
  customers: (params: CustomerListParams) => ['sales', 'customers', params] as const,
  customerDetail: (id: string) => ['sales', 'customers', 'detail', id] as const,
  quotations: (params: QuotationListParams) => ['sales', 'quotations', params] as const,
  quotationDetail: (id: string) => ['sales', 'quotations', 'detail', id] as const,
  orders: (params: SalesOrderListParams) => ['sales', 'orders', params] as const,
  orderDetail: (id: string) => ['sales', 'orders', 'detail', id] as const,
  activeProducts: ['sales', 'active-products'] as const,
  activeWarehouses: ['sales', 'active-warehouses'] as const,
  warehouseLocations: (warehouseId: string) => ['sales', 'warehouse-locations', warehouseId] as const
};

export function useCustomersQuery(params: CustomerListParams) {
  return useQuery({
    queryKey: salesKeys.customers(params),
    queryFn: ({ signal }) => getCustomers(params, signal)
  });
}

export function useCustomerDetailQuery(id: string | undefined) {
  return useQuery({
    queryKey: salesKeys.customerDetail(id ?? ''),
    queryFn: ({ signal }) => getCustomerById(id!, signal),
    enabled: Boolean(id)
  });
}

export function useCreateCustomerMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: CreateCustomerRequest) => createCustomer(req),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['sales', 'customers'] });
    }
  });
}

export function useUpdateCustomerMutation(id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: UpdateCustomerRequest) => updateCustomer(id, req),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['sales', 'customers'] });
      queryClient.invalidateQueries({ queryKey: salesKeys.customerDetail(id) });
    }
  });
}

export function useToggleCustomerStatusMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, activate }: { id: string; activate: boolean }) =>
      activate ? activateCustomer(id) : deactivateCustomer(id),
    onSuccess: (_, variables) => {
      queryClient.invalidateQueries({ queryKey: ['sales', 'customers'] });
      queryClient.invalidateQueries({ queryKey: salesKeys.customerDetail(variables.id) });
    }
  });
}

export function useQuotationsQuery(params: QuotationListParams) {
  return useQuery({
    queryKey: salesKeys.quotations(params),
    queryFn: ({ signal }) => getQuotations(params, signal)
  });
}

export function useQuotationDetailQuery(id: string | undefined) {
  return useQuery({
    queryKey: salesKeys.quotationDetail(id ?? ''),
    queryFn: ({ signal }) => getQuotationById(id!, signal),
    enabled: Boolean(id)
  });
}

export function useCreateQuotationMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: CreateQuotationRequest) => createQuotation(req),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['sales', 'quotations'] });
    }
  });
}

export function useUpdateQuotationMutation(id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: UpdateQuotationRequest) => updateQuotation(id, req),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['sales', 'quotations'] });
      queryClient.invalidateQueries({ queryKey: salesKeys.quotationDetail(id) });
    }
  });
}

export function useSendQuotationMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => sendQuotation(id),
    onSuccess: (_, id) => {
      queryClient.invalidateQueries({ queryKey: ['sales', 'quotations'] });
      queryClient.invalidateQueries({ queryKey: salesKeys.quotationDetail(id) });
    }
  });
}

export function useCancelQuotationMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => cancelQuotation(id),
    onSuccess: (_, id) => {
      queryClient.invalidateQueries({ queryKey: ['sales', 'quotations'] });
      queryClient.invalidateQueries({ queryKey: salesKeys.quotationDetail(id) });
    }
  });
}

export function useConvertQuotationMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => convertQuotationToOrder(id),
    onSuccess: (_, id) => {
      queryClient.invalidateQueries({ queryKey: ['sales', 'quotations'] });
      queryClient.invalidateQueries({ queryKey: salesKeys.quotationDetail(id) });
      queryClient.invalidateQueries({ queryKey: ['sales', 'orders'] });
    }
  });
}

export function useSalesOrdersQuery(params: SalesOrderListParams) {
  return useQuery({
    queryKey: salesKeys.orders(params),
    queryFn: ({ signal }) => getSalesOrders(params, signal)
  });
}

export function useSalesOrderDetailQuery(id: string | undefined) {
  return useQuery({
    queryKey: salesKeys.orderDetail(id ?? ''),
    queryFn: ({ signal }) => getSalesOrderById(id!, signal),
    enabled: Boolean(id)
  });
}

export function useCreateSalesOrderMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: CreateSalesOrderRequest) => createSalesOrder(req),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['sales', 'orders'] });
    }
  });
}

export function useUpdateSalesOrderMutation(id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: UpdateSalesOrderRequest) => updateSalesOrder(id, req),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['sales', 'orders'] });
      queryClient.invalidateQueries({ queryKey: salesKeys.orderDetail(id) });
    }
  });
}

export function useConfirmSalesOrderMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => confirmSalesOrder(id),
    onSuccess: (_, id) => {
      queryClient.invalidateQueries({ queryKey: ['sales', 'orders'] });
      queryClient.invalidateQueries({ queryKey: salesKeys.orderDetail(id) });
    }
  });
}

export function useCancelSalesOrderMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => cancelSalesOrder(id),
    onSuccess: (_, id) => {
      queryClient.invalidateQueries({ queryKey: ['sales', 'orders'] });
      queryClient.invalidateQueries({ queryKey: salesKeys.orderDetail(id) });
    }
  });
}

export function useRecordDeliveryMutation(orderId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: RecordDeliveryRequest) => recordSalesOrderDelivery(orderId, req),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['sales', 'orders'] });
      queryClient.invalidateQueries({ queryKey: salesKeys.orderDetail(orderId) });
      queryClient.invalidateQueries({ queryKey: ['inventory-warehouses'] });
    }
  });
}

export function useSalesProductsQuery() {
  return useQuery({
    queryKey: salesKeys.activeProducts,
    queryFn: ({ signal }) => getCatalogProducts({ isActive: true, page: 1, pageSize: 200 }, signal)
  });
}

export function useSalesWarehousesQuery() {
  return useQuery({
    queryKey: salesKeys.activeWarehouses,
    queryFn: ({ signal }) => getWarehouses({ isActive: true, page: 1, pageSize: 200 }, signal)
  });
}

export function useSalesWarehouseLocationsQuery(warehouseId: string | undefined) {
  return useQuery({
    queryKey: salesKeys.warehouseLocations(warehouseId ?? ''),
    queryFn: ({ signal }) =>
      getLocations(warehouseId!, { isActive: true, page: 1, pageSize: 200 }, signal),
    enabled: Boolean(warehouseId)
  });
}
