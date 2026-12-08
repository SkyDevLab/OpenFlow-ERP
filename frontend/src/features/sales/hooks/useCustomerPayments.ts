import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { AccountDto, getAccounts } from '../../../api/accountingApi';
import {
  allocateCustomerPayment,
  AllocateCustomerPaymentRequest,
  cancelCustomerPayment,
  createCustomerPayment,
  CreateCustomerPaymentRequest,
  CustomerPaymentListParams,
  getCustomerPaymentById,
  getCustomerPayments,
  isInvoicePayable,
  postCustomerPayment,
  reverseCustomerPayment,
  ReverseCustomerPaymentRequest
} from '../../../api/customerPaymentsApi';
import { getSalesInvoices, SalesInvoiceSummaryDto } from '../../../api/salesInvoicesApi';

export const customerPaymentKeys = {
  all: ['sales', 'payments'] as const,
  list: (params: CustomerPaymentListParams) => ['sales', 'payments', 'list', params] as const,
  detail: (id: string) => ['sales', 'payments', 'detail', id] as const,
  customerInvoices: (customerId: string) =>
    ['sales', 'payments', 'customer-invoices', customerId] as const,
  cashBankAccounts: ['sales', 'payments', 'cash-bank-accounts'] as const
};

export function useCustomerPaymentsQuery(params: CustomerPaymentListParams = {}) {
  return useQuery({
    queryKey: customerPaymentKeys.list(params),
    queryFn: ({ signal }) => getCustomerPayments(params, signal)
  });
}

export function useCustomerPaymentDetailQuery(id: string | undefined) {
  return useQuery({
    queryKey: customerPaymentKeys.detail(id ?? ''),
    queryFn: ({ signal }) => getCustomerPaymentById(id!, signal),
    enabled: Boolean(id)
  });
}

export function useCustomerOutstandingInvoicesQuery(
  customerId: string | undefined,
  enabled = true
) {
  return useQuery({
    queryKey: customerPaymentKeys.customerInvoices(customerId ?? ''),
    queryFn: async ({ signal }): Promise<SalesInvoiceSummaryDto[]> => {
      const result = await getSalesInvoices(
        { customerId: customerId!, page: 1, pageSize: 200 },
        signal
      );
      return result.items.filter(isInvoicePayable);
    },
    enabled: enabled && Boolean(customerId)
  });
}

export function useCashBankAssetAccountsQuery(enabled = true) {
  return useQuery({
    queryKey: customerPaymentKeys.cashBankAccounts,
    queryFn: async ({ signal }): Promise<AccountDto[]> => {
      const result = await getAccounts(
        { isActive: true, type: 'Asset', page: 1, pageSize: 200 },
        signal
      );
      return result.items.filter((a) => a.isPostable);
    },
    enabled
  });
}

export function useCreateCustomerPaymentMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      req,
      idempotencyKey
    }: {
      req: CreateCustomerPaymentRequest;
      idempotencyKey?: string;
    }) => createCustomerPayment(req, idempotencyKey),
    onSuccess: (data) => {
      queryClient.setQueryData(customerPaymentKeys.detail(data.id), data);
      void queryClient.invalidateQueries({ queryKey: customerPaymentKeys.all });
      void queryClient.invalidateQueries({ queryKey: ['sales', 'invoices'] });
    }
  });
}

export function useAllocateCustomerPaymentMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, req }: { id: string; req: AllocateCustomerPaymentRequest }) =>
      allocateCustomerPayment(id, req),
    onSuccess: (data) => {
      queryClient.setQueryData(customerPaymentKeys.detail(data.id), data);
      void queryClient.invalidateQueries({ queryKey: customerPaymentKeys.all });
      void queryClient.invalidateQueries({ queryKey: ['sales', 'invoices'] });
    }
  });
}

export function usePostCustomerPaymentMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, idempotencyKey }: { id: string; idempotencyKey?: string }) =>
      postCustomerPayment(id, idempotencyKey),
    onSuccess: (data) => {
      queryClient.setQueryData(customerPaymentKeys.detail(data.id), data);
      void queryClient.invalidateQueries({ queryKey: customerPaymentKeys.all });
      void queryClient.invalidateQueries({ queryKey: ['sales', 'invoices'] });
      void queryClient.invalidateQueries({ queryKey: ['accounting', 'journals'] });
    }
  });
}

export function useCancelCustomerPaymentMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => cancelCustomerPayment(id),
    onSuccess: (data) => {
      queryClient.setQueryData(customerPaymentKeys.detail(data.id), data);
      void queryClient.invalidateQueries({ queryKey: customerPaymentKeys.all });
      void queryClient.invalidateQueries({ queryKey: ['sales', 'invoices'] });
    }
  });
}

export function useReverseCustomerPaymentMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, req }: { id: string; req: ReverseCustomerPaymentRequest }) =>
      reverseCustomerPayment(id, req),
    onSuccess: (data) => {
      queryClient.setQueryData(customerPaymentKeys.detail(data.id), data);
      void queryClient.invalidateQueries({ queryKey: customerPaymentKeys.all });
      void queryClient.invalidateQueries({ queryKey: ['sales', 'invoices'] });
      void queryClient.invalidateQueries({ queryKey: ['accounting', 'journals'] });
    }
  });
}
