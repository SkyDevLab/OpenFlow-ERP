import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { AccountDto, getAccounts } from '../../../api/accountingApi';
import { getSalesOrderById, getSalesOrders } from '../../../api/salesApi';
import {
  cancelSalesInvoice,
  createSalesInvoiceFromOrder,
  CreateSalesInvoiceRequest,
  getSalesInvoiceById,
  getSalesInvoices,
  postSalesInvoice,
  PostSalesInvoiceRequest,
  SalesInvoiceListParams,
  submitSalesInvoice
} from '../../../api/salesInvoicesApi';
import { salesKeys } from './useSales';

export const salesInvoiceKeys = {
  all: ['sales', 'invoices'] as const,
  list: (params: SalesInvoiceListParams) => ['sales', 'invoices', 'list', params] as const,
  detail: (id: string) => ['sales', 'invoices', 'detail', id] as const,
  sourceOrders: ['sales', 'invoices', 'source-orders'] as const,
  sourceOrderDetail: (salesOrderId: string) =>
    ['sales', 'invoices', 'source-order-detail', salesOrderId] as const,
  postableAccounts: ['sales', 'invoices', 'postable-accounts'] as const
};

export function useSalesInvoicesQuery(params: SalesInvoiceListParams = {}) {
  return useQuery({
    queryKey: salesInvoiceKeys.list(params),
    queryFn: ({ signal }) => getSalesInvoices(params, signal)
  });
}

export function useSalesInvoiceDetailQuery(id: string | undefined) {
  return useQuery({
    queryKey: salesInvoiceKeys.detail(id ?? ''),
    queryFn: ({ signal }) => getSalesInvoiceById(id!, signal),
    enabled: Boolean(id)
  });
}

export function useSalesOrdersForInvoicingQuery(enabled = true) {
  return useQuery({
    queryKey: salesInvoiceKeys.sourceOrders,
    queryFn: ({ signal }) => getSalesOrders({ page: 1, pageSize: 100 }, signal),
    enabled
  });
}

export function useSalesOrderForInvoiceDetailQuery(
  salesOrderId: string | undefined,
  enabled = true
) {
  return useQuery({
    queryKey: salesInvoiceKeys.sourceOrderDetail(salesOrderId ?? ''),
    queryFn: ({ signal }) => getSalesOrderById(salesOrderId!, signal),
    enabled: enabled && Boolean(salesOrderId)
  });
}

export function useSalesPostableAccountsQuery(enabled = true) {
  return useQuery({
    queryKey: salesInvoiceKeys.postableAccounts,
    queryFn: async ({ signal }): Promise<AccountDto[]> => {
      const result = await getAccounts({ isActive: true, page: 1, pageSize: 200 }, signal);
      return result.items.filter((a) => a.isPostable);
    },
    enabled
  });
}

export function useCreateSalesInvoiceMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      salesOrderId,
      req
    }: {
      salesOrderId: string;
      req: CreateSalesInvoiceRequest;
    }) => createSalesInvoiceFromOrder(salesOrderId, req),
    onSuccess: (data) => {
      queryClient.setQueryData(salesInvoiceKeys.detail(data.id), data);
      void queryClient.invalidateQueries({ queryKey: salesInvoiceKeys.all });
      if (data.salesOrderId) {
        void queryClient.invalidateQueries({
          queryKey: salesInvoiceKeys.sourceOrderDetail(data.salesOrderId)
        });
        void queryClient.invalidateQueries({
          queryKey: salesKeys.orderDetail(data.salesOrderId)
        });
      }
    }
  });
}

export function useSubmitSalesInvoiceMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => submitSalesInvoice(id),
    onSuccess: (data) => {
      queryClient.setQueryData(salesInvoiceKeys.detail(data.id), data);
      void queryClient.invalidateQueries({ queryKey: salesInvoiceKeys.all });
    }
  });
}

export function usePostSalesInvoiceMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      id,
      req,
      idempotencyKey
    }: {
      id: string;
      req: PostSalesInvoiceRequest;
      idempotencyKey: string;
    }) => postSalesInvoice(id, req, idempotencyKey),
    onSuccess: (data) => {
      queryClient.setQueryData(salesInvoiceKeys.detail(data.id), data);
      void queryClient.invalidateQueries({ queryKey: salesInvoiceKeys.all });
      void queryClient.invalidateQueries({ queryKey: ['accounting', 'journals'] });
    }
  });
}

export function useCancelSalesInvoiceMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => cancelSalesInvoice(id),
    onSuccess: (data) => {
      queryClient.setQueryData(salesInvoiceKeys.detail(data.id), data);
      void queryClient.invalidateQueries({ queryKey: salesInvoiceKeys.all });
      if (data.salesOrderId) {
        void queryClient.invalidateQueries({
          queryKey: salesInvoiceKeys.sourceOrderDetail(data.salesOrderId)
        });
      }
    }
  });
}
