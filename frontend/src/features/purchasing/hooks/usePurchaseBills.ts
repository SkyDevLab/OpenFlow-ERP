import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { AccountDto, getAccounts } from '../../../api/accountingApi';
import { getPurchaseOrderById, getPurchaseOrders } from '../../../api/purchasingApi';
import {
  cancelPurchaseBill,
  createPurchaseBillFromOrder,
  CreatePurchaseBillRequest,
  getPurchaseBillById,
  getPurchaseBills,
  postPurchaseBill,
  PostPurchaseBillRequest,
  PurchaseBillListParams,
  submitPurchaseBill
} from '../../../api/purchaseBillsApi';
import { purchasingKeys } from './usePurchasing';

export const purchaseBillKeys = {
  all: ['purchasing', 'bills'] as const,
  list: (params: PurchaseBillListParams) => ['purchasing', 'bills', 'list', params] as const,
  detail: (id: string) => ['purchasing', 'bills', 'detail', id] as const,
  sourceOrders: ['purchasing', 'bills', 'source-orders'] as const,
  sourceOrderDetail: (purchaseOrderId: string) =>
    ['purchasing', 'bills', 'source-order-detail', purchaseOrderId] as const,
  postableAccounts: ['purchasing', 'bills', 'postable-accounts'] as const
};

export function usePurchaseBillsQuery(params: PurchaseBillListParams = {}) {
  return useQuery({
    queryKey: purchaseBillKeys.list(params),
    queryFn: ({ signal }) => getPurchaseBills(params, signal)
  });
}

export function usePurchaseBillDetailQuery(id: string | undefined) {
  return useQuery({
    queryKey: purchaseBillKeys.detail(id ?? ''),
    queryFn: ({ signal }) => getPurchaseBillById(id!, signal),
    enabled: Boolean(id)
  });
}

export function usePurchaseOrdersForBillingQuery(enabled = true) {
  return useQuery({
    queryKey: purchaseBillKeys.sourceOrders,
    queryFn: ({ signal }) => getPurchaseOrders({ page: 1, pageSize: 100 }, signal),
    enabled
  });
}

export function usePurchaseOrderForBillDetailQuery(
  purchaseOrderId: string | undefined,
  enabled = true
) {
  return useQuery({
    queryKey: purchaseBillKeys.sourceOrderDetail(purchaseOrderId ?? ''),
    queryFn: ({ signal }) => getPurchaseOrderById(purchaseOrderId!, signal),
    enabled: enabled && Boolean(purchaseOrderId)
  });
}

export function usePurchasingPostableAccountsQuery(enabled = true) {
  return useQuery({
    queryKey: purchaseBillKeys.postableAccounts,
    queryFn: async ({ signal }): Promise<AccountDto[]> => {
      const result = await getAccounts({ isActive: true, page: 1, pageSize: 200 }, signal);
      return result.items.filter((a) => a.isPostable);
    },
    enabled
  });
}

export function useCreatePurchaseBillMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      purchaseOrderId,
      req
    }: {
      purchaseOrderId: string;
      req: CreatePurchaseBillRequest;
    }) => createPurchaseBillFromOrder(purchaseOrderId, req),
    onSuccess: (data) => {
      queryClient.setQueryData(purchaseBillKeys.detail(data.id), data);
      void queryClient.invalidateQueries({ queryKey: purchaseBillKeys.all });
      if (data.purchaseOrderId) {
        void queryClient.invalidateQueries({
          queryKey: purchaseBillKeys.sourceOrderDetail(data.purchaseOrderId)
        });
        void queryClient.invalidateQueries({
          queryKey: purchasingKeys.order(data.purchaseOrderId)
        });
      }
    }
  });
}

export function useSubmitPurchaseBillMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => submitPurchaseBill(id),
    onSuccess: (data) => {
      queryClient.setQueryData(purchaseBillKeys.detail(data.id), data);
      void queryClient.invalidateQueries({ queryKey: purchaseBillKeys.all });
    }
  });
}

export function usePostPurchaseBillMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      id,
      req,
      idempotencyKey
    }: {
      id: string;
      req: PostPurchaseBillRequest;
      idempotencyKey: string;
    }) => postPurchaseBill(id, req, idempotencyKey),
    onSuccess: (data) => {
      queryClient.setQueryData(purchaseBillKeys.detail(data.id), data);
      void queryClient.invalidateQueries({ queryKey: purchaseBillKeys.all });
      void queryClient.invalidateQueries({ queryKey: ['accounting', 'journals'] });
    }
  });
}

export function useCancelPurchaseBillMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => cancelPurchaseBill(id),
    onSuccess: (data) => {
      queryClient.setQueryData(purchaseBillKeys.detail(data.id), data);
      void queryClient.invalidateQueries({ queryKey: purchaseBillKeys.all });
      if (data.purchaseOrderId) {
        void queryClient.invalidateQueries({
          queryKey: purchaseBillKeys.sourceOrderDetail(data.purchaseOrderId)
        });
      }
    }
  });
}
