import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  AccountListParams,
  activateAccount,
  createAccount,
  CreateAccountRequest,
  createJournal,
  deactivateAccount,
  deleteJournal,
  getAccountById,
  getAccounts,
  getAccountTree,
  getJournalById,
  getJournals,
  JournalEntryRequest,
  JournalListParams,
  postJournal,
  revertJournalToDraft,
  reverseJournal,
  ReverseJournalRequest,
  submitJournal,
  updateAccount,
  UpdateAccountRequest,
  updateJournal
} from '../../../api/accountingApi';

export const accountingKeys = {
  all: ['accounting'] as const,
  accounts: (params: AccountListParams) => ['accounting', 'accounts', 'list', params] as const,
  accountTree: ['accounting', 'accounts', 'tree'] as const,
  accountDetail: (id: string) => ['accounting', 'accounts', 'detail', id] as const,
  journals: (params: JournalListParams) => ['accounting', 'journals', 'list', params] as const,
  journalDetail: (id: string) => ['accounting', 'journals', 'detail', id] as const,
  postableAccounts: ['accounting', 'accounts', 'postable'] as const
};

export function useAccountsQuery(params: AccountListParams) {
  return useQuery({
    queryKey: accountingKeys.accounts(params),
    queryFn: ({ signal }) => getAccounts(params, signal)
  });
}

export function useAccountTreeQuery() {
  return useQuery({
    queryKey: accountingKeys.accountTree,
    queryFn: ({ signal }) => getAccountTree(signal)
  });
}

export function useAccountDetailQuery(id: string | undefined) {
  return useQuery({
    queryKey: accountingKeys.accountDetail(id ?? ''),
    queryFn: ({ signal }) => getAccountById(id!, signal),
    enabled: Boolean(id)
  });
}

/** Active, postable accounts for the journal line account picker. */
export function usePostableAccountsQuery() {
  return useQuery({
    queryKey: accountingKeys.postableAccounts,
    queryFn: async ({ signal }) => {
      const pageSize = 200;
      const first = await getAccounts({ isActive: true, page: 1, pageSize }, signal);
      const items = [...first.items];
      const pages = Math.ceil(first.totalCount / pageSize);
      for (let page = 2; page <= pages; page++) {
        const next = await getAccounts({ isActive: true, page, pageSize }, signal);
        items.push(...next.items);
      }
      return items.filter((a) => a.isPostable && a.isActive).sort((a, b) => a.code.localeCompare(b.code));
    }
  });
}

export function useCreateAccountMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: CreateAccountRequest) => createAccount(req),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['accounting', 'accounts'] })
  });
}

export function useUpdateAccountMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, req }: { id: string; req: UpdateAccountRequest }) => updateAccount(id, req),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['accounting', 'accounts'] })
  });
}

export function useToggleAccountStatusMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, activate }: { id: string; activate: boolean }) =>
      activate ? activateAccount(id) : deactivateAccount(id),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['accounting', 'accounts'] })
  });
}

export function useJournalsQuery(params: JournalListParams) {
  return useQuery({
    queryKey: accountingKeys.journals(params),
    queryFn: ({ signal }) => getJournals(params, signal)
  });
}

export function useJournalDetailQuery(id: string | undefined) {
  return useQuery({
    queryKey: accountingKeys.journalDetail(id ?? ''),
    queryFn: ({ signal }) => getJournalById(id!, signal),
    enabled: Boolean(id)
  });
}

export function useCreateJournalMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: JournalEntryRequest) => createJournal(req),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['accounting', 'journals'] })
  });
}

export function useUpdateJournalMutation(id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: JournalEntryRequest) => updateJournal(id, req),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['accounting', 'journals'] })
  });
}

export function useDeleteJournalMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => deleteJournal(id),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['accounting', 'journals'] })
  });
}

export function useJournalTransitionMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, action }: { id: string; action: 'submit' | 'revert' | 'post' }) =>
      action === 'submit' ? submitJournal(id) : action === 'post' ? postJournal(id) : revertJournalToDraft(id),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['accounting', 'journals'] })
  });
}

export function useReverseJournalMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, req }: { id: string; req: ReverseJournalRequest }) => reverseJournal(id, req),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['accounting', 'journals'] })
  });
}
