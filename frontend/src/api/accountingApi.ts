import { httpClient } from './httpClient';
import { PagedResult } from './inventoryTypes';

export type AccountType = 'Asset' | 'Liability' | 'Equity' | 'Revenue' | 'Expense';
export type NormalBalance = 'Debit' | 'Credit';
export type ControlAccountType = 'AccountsReceivable' | 'AccountsPayable' | 'Inventory' | 'Other';
export type JournalStatus = 'Draft' | 'Submitted' | 'Posted' | 'Reversed';

export interface AccountDto {
  id: string;
  code: string;
  name: string;
  description: string | null;
  type: AccountType;
  normalBalance: NormalBalance;
  parentAccountId: string | null;
  isActive: boolean;
  isControlAccount: boolean;
  controlAccountType: ControlAccountType | null;
  isPostable: boolean;
  hasChildren: boolean;
}

export interface AccountTreeNodeDto extends AccountDto {
  children: AccountTreeNodeDto[];
}

export interface AccountListParams {
  search?: string;
  type?: AccountType;
  isActive?: boolean;
  page?: number;
  pageSize?: number;
}

export interface CreateAccountRequest {
  code: string;
  name: string;
  description: string | null;
  type: AccountType;
  parentAccountId: string | null;
  isControlAccount: boolean;
  controlAccountType: ControlAccountType | null;
}

export interface UpdateAccountRequest {
  name: string;
  description: string | null;
  parentAccountId: string | null;
  isControlAccount: boolean;
  controlAccountType: ControlAccountType | null;
}

export interface JournalEntryDto {
  id: string;
  journalNumber: string;
  entryDate: string;
  fiscalPeriodId: string | null;
  currencyCode: string;
  description: string;
  referenceNumber: string | null;
  status: JournalStatus;
  sourceModule: string | null;
  totalDebit: number;
  totalCredit: number;
  reversesJournalId: string | null;
  reversedByJournalId: string | null;
  postedAtUtc: string | null;
  createdAtUtc: string;
}

export interface JournalEntryLineDto {
  id: string;
  lineNumber: number;
  accountId: string;
  accountCode: string;
  accountName: string;
  description: string | null;
  debit: number;
  credit: number;
}

export interface JournalEntryDetailDto extends JournalEntryDto {
  lines: JournalEntryLineDto[];
}

export interface JournalListParams {
  search?: string;
  status?: JournalStatus;
  fromDate?: string;
  toDate?: string;
  page?: number;
  pageSize?: number;
}

export interface JournalLineRequest {
  accountId: string;
  description: string | null;
  debit: number;
  credit: number;
}

export interface JournalEntryRequest {
  entryDate: string;
  description: string;
  referenceNumber: string | null;
  lines: JournalLineRequest[];
}

export interface ReverseJournalRequest {
  reversalDate: string | null;
  reason: string | null;
}

const BASE = '/api/accounting';

function buildQuery(params: Record<string, string | number | boolean | undefined>): string {
  const searchParams = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && value !== '') {
      searchParams.set(key, String(value));
    }
  }
  return searchParams.toString();
}

const enc = encodeURIComponent;

export function getAccounts(
  params: AccountListParams = {},
  signal?: AbortSignal
): Promise<PagedResult<AccountDto>> {
  const query = buildQuery({
    search: params.search?.trim() || undefined,
    type: params.type,
    isActive: params.isActive,
    page: params.page ?? 1,
    pageSize: params.pageSize ?? 20
  });
  return httpClient.request<PagedResult<AccountDto>>(`${BASE}/accounts?${query}`, { signal });
}

export function getAccountTree(signal?: AbortSignal): Promise<AccountTreeNodeDto[]> {
  return httpClient.request<AccountTreeNodeDto[]>(`${BASE}/accounts/tree`, { signal });
}

export function getAccountById(id: string, signal?: AbortSignal): Promise<AccountDto> {
  return httpClient.request<AccountDto>(`${BASE}/accounts/${enc(id)}`, { signal });
}

export function createAccount(req: CreateAccountRequest): Promise<AccountDto> {
  return httpClient.request<AccountDto>(`${BASE}/accounts`, {
    method: 'POST',
    body: JSON.stringify(req)
  });
}

export function updateAccount(id: string, req: UpdateAccountRequest): Promise<AccountDto> {
  return httpClient.request<AccountDto>(`${BASE}/accounts/${enc(id)}`, {
    method: 'PUT',
    body: JSON.stringify(req)
  });
}

export function deactivateAccount(id: string): Promise<void> {
  return httpClient.request<void>(`${BASE}/accounts/${enc(id)}/deactivate`, { method: 'POST' });
}

export function activateAccount(id: string): Promise<void> {
  return httpClient.request<void>(`${BASE}/accounts/${enc(id)}/activate`, { method: 'POST' });
}

export function getJournals(
  params: JournalListParams = {},
  signal?: AbortSignal
): Promise<PagedResult<JournalEntryDto>> {
  const query = buildQuery({
    search: params.search?.trim() || undefined,
    status: params.status,
    fromDate: params.fromDate,
    toDate: params.toDate,
    page: params.page ?? 1,
    pageSize: params.pageSize ?? 20
  });
  return httpClient.request<PagedResult<JournalEntryDto>>(`${BASE}/journals?${query}`, { signal });
}

export function getJournalById(id: string, signal?: AbortSignal): Promise<JournalEntryDetailDto> {
  return httpClient.request<JournalEntryDetailDto>(`${BASE}/journals/${enc(id)}`, { signal });
}

export function createJournal(req: JournalEntryRequest): Promise<JournalEntryDetailDto> {
  return httpClient.request<JournalEntryDetailDto>(`${BASE}/journals`, {
    method: 'POST',
    body: JSON.stringify(req)
  });
}

export function updateJournal(id: string, req: JournalEntryRequest): Promise<JournalEntryDetailDto> {
  return httpClient.request<JournalEntryDetailDto>(`${BASE}/journals/${enc(id)}`, {
    method: 'PUT',
    body: JSON.stringify(req)
  });
}

export function deleteJournal(id: string): Promise<void> {
  return httpClient.request<void>(`${BASE}/journals/${enc(id)}`, { method: 'DELETE' });
}

function journalAction(id: string, action: string): Promise<JournalEntryDetailDto> {
  return httpClient.request<JournalEntryDetailDto>(`${BASE}/journals/${enc(id)}/${action}`, {
    method: 'POST'
  });
}

export const submitJournal = (id: string) => journalAction(id, 'submit');
export const revertJournalToDraft = (id: string) => journalAction(id, 'revert-to-draft');
export const postJournal = (id: string) => journalAction(id, 'post');

export function reverseJournal(id: string, req: ReverseJournalRequest): Promise<JournalEntryDetailDto> {
  return httpClient.request<JournalEntryDetailDto>(`${BASE}/journals/${enc(id)}/reverse`, {
    method: 'POST',
    body: JSON.stringify(req)
  });
}
