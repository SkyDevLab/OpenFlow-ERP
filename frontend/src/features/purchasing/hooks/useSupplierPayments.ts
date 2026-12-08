import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { AccountDto, getAccounts } from '../../../api/accountingApi';
import { getPurchaseBills, PurchaseBillSummaryDto } from '../../../api/purchaseBillsApi';
import { getSuppliers } from '../../../api/purchasingApi';
import {
  allocateSupplierPayment,
  AllocateSupplierPaymentRequest,
  cancelSupplierPayment,
  createSupplierPayment,
  CreateSupplierPaymentRequest,
  getSupplierPaymentById,
  getSupplierPayments,
  isBillPayableStatus,
  postSupplierPayment,
  reverseSupplierPayment,
  ReverseSupplierPaymentRequest,
  SupplierPaymentListParams
} from '../../../api/supplierPaymentsApi';

export const supplierPaymentKeys = {
  all: ['purchasing', 'payments'] as const,
  list: (params: SupplierPaymentListParams) => ['purchasing', 'payments', 'list', params] as const,
  detail: (id: string) => ['purchasing', 'payments', 'detail', id] as const,
  activeSuppliers: ['purchasing', 'payments', 'active-suppliers'] as const,
  supplierBills: (supplierId: string) =>
    ['purchasing', 'payments', 'supplier-bills', supplierId] as const,
  cashBankAccounts: ['purchasing', 'payments', 'cash-bank-accounts'] as const
};

export function useSupplierPaymentsQuery(params: SupplierPaymentListParams = {}) {
  return useQuery({
    queryKey: supplierPaymentKeys.list(params),
    queryFn: ({ signal }) => getSupplierPayments(params, signal)
  });
}

export function useSupplierPaymentDetailQuery(id: string | undefined) {
  return useQuery({
    queryKey: supplierPaymentKeys.detail(id ?? ''),
    queryFn: ({ signal }) => getSupplierPaymentById(id!, signal),
    enabled: Boolean(id)
  });
}

export function useActiveSuppliersForPaymentsQuery(enabled = true) {
  return useQuery({
    queryKey: supplierPaymentKeys.activeSuppliers,
    queryFn: ({ signal }) => getSuppliers({ isActive: true, page: 1, pageSize: 200 }, signal),
    enabled
  });
}

export function useSupplierPayableBillsQuery(supplierId: string | undefined, enabled = true) {
  return useQuery({
    queryKey: supplierPaymentKeys.supplierBills(supplierId ?? ''),
    queryFn: async ({ signal }): Promise<PurchaseBillSummaryDto[]> => {
      const result = await getPurchaseBills(
        { supplierId, page: 1, pageSize: 200 },
        signal
      );
      return result.items.filter(
        (bill) => bill.outstandingAmount > 0 && isBillPayableStatus(bill.status)
      );
    },
    enabled: enabled && Boolean(supplierId)
  });
}

export function useCashBankAssetAccountsQuery(enabled = true) {
  return useQuery({
    queryKey: supplierPaymentKeys.cashBankAccounts,
    queryFn: async ({ signal }): Promise<AccountDto[]> => {
      const result = await getAccounts(
        { isActive: true, type: 'Asset', page: 1, pageSize: 200 },
        signal
      );
      return result.items.filter((account) => account.isPostable);
    },
    enabled
  });
}

export function useCreateSupplierPaymentMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      req,
      idempotencyKey
    }: {
      req: CreateSupplierPaymentRequest;
      idempotencyKey?: string;
    }) => createSupplierPayment(req, idempotencyKey),
    onSuccess: (data) => {
      queryClient.setQueryData(supplierPaymentKeys.detail(data.id), data);
      void queryClient.invalidateQueries({ queryKey: supplierPaymentKeys.all });
      void queryClient.invalidateQueries({ queryKey: ['purchasing', 'bills'] });
    }
  });
}

export function useAllocateSupplierPaymentMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      id,
      req
    }: {
      id: string;
      req: AllocateSupplierPaymentRequest;
    }) => allocateSupplierPayment(id, req),
    onSuccess: (data) => {
      queryClient.setQueryData(supplierPaymentKeys.detail(data.id), data);
      void queryClient.invalidateQueries({ queryKey: supplierPaymentKeys.all });
      void queryClient.invalidateQueries({ queryKey: ['purchasing', 'bills'] });
    }
  });
}

export function usePostSupplierPaymentMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      id,
      idempotencyKey
    }: {
      id: string;
      idempotencyKey?: string;
    }) => postSupplierPayment(id, idempotencyKey),
    onSuccess: (data) => {
      queryClient.setQueryData(supplierPaymentKeys.detail(data.id), data);
      void queryClient.invalidateQueries({ queryKey: supplierPaymentKeys.all });
      void queryClient.invalidateQueries({ queryKey: ['purchasing', 'bills'] });
      void queryClient.invalidateQueries({ queryKey: ['accounting', 'journals'] });
    }
  });
}

export function useCancelSupplierPaymentMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => cancelSupplierPayment(id),
    onSuccess: (data) => {
      queryClient.setQueryData(supplierPaymentKeys.detail(data.id), data);
      void queryClient.invalidateQueries({ queryKey: supplierPaymentKeys.all });
      void queryClient.invalidateQueries({ queryKey: ['purchasing', 'bills'] });
    }
  });
}

export function useReverseSupplierPaymentMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      id,
      req
    }: {
      id: string;
      req: ReverseSupplierPaymentRequest;
    }) => reverseSupplierPayment(id, req),
    onSuccess: (data) => {
      queryClient.setQueryData(supplierPaymentKeys.detail(data.id), data);
      void queryClient.invalidateQueries({ queryKey: supplierPaymentKeys.all });
      void queryClient.invalidateQueries({ queryKey: ['purchasing', 'bills'] });
      void queryClient.invalidateQueries({ queryKey: ['accounting', 'journals'] });
    }
  });
}
