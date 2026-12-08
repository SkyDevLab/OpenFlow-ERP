import { AccountType, NormalBalance } from './accountingApi';
import { httpClient } from './httpClient';
import { PagedResult } from './inventoryTypes';

export interface GeneralLedgerLineDto {
  journalEntryId: string;
  journalNumber: string;
  entryDate: string;
  accountId: string;
  accountCode: string;
  accountName: string;
  sourceModule: string | null;
  sourceDocumentType: string | null;
  sourceDocumentId: string | null;
  referenceNumber: string | null;
  description: string;
  lineDescription: string | null;
  debit: number;
  credit: number;
  runningBalance: number;
}

export interface GeneralLedgerReportDto {
  accountId: string | null;
  accountCode: string | null;
  accountName: string | null;
  normalBalance: NormalBalance | null;
  fromDate: string | null;
  toDate: string | null;
  fiscalPeriodId: string | null;
  currencyCode: string;
  openingBalance: number;
  totalDebit: number;
  totalCredit: number;
  closingBalance: number;
  lines: PagedResult<GeneralLedgerLineDto>;
}

export interface GeneralLedgerParams {
  accountId?: string;
  fromDate?: string;
  toDate?: string;
  fiscalPeriodId?: string;
  page?: number;
  pageSize?: number;
}

export interface TrialBalanceRowDto {
  accountId: string;
  accountCode: string;
  accountName: string;
  accountType?: AccountType;
  type?: AccountType;
  normalBalance?: NormalBalance;
  openingDebit: number;
  openingCredit: number;
  periodDebit: number;
  periodCredit: number;
  closingDebit: number;
  closingCredit: number;
}

export interface TrialBalanceReportDto {
  fromDate: string | null;
  toDate: string | null;
  fiscalPeriodId: string | null;
  currencyCode: string;
  rows: TrialBalanceRowDto[];
  totalOpeningDebit: number;
  totalOpeningCredit: number;
  totalPeriodDebit: number;
  totalPeriodCredit: number;
  totalClosingDebit: number;
  totalClosingCredit: number;
  isBalanced: boolean;
}

export interface TrialBalanceParams {
  fromDate?: string;
  toDate?: string;
  fiscalPeriodId?: string;
  includeZeroBalances?: boolean;
}

const REPORTS_BASE = '/api/accounting/reports';

function buildQuery(params: Record<string, string | number | boolean | undefined>): string {
  const searchParams = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && value !== '') {
      searchParams.set(key, String(value));
    }
  }
  const qs = searchParams.toString();
  return qs ? `?${qs}` : '';
}

export function getGeneralLedger(
  params: GeneralLedgerParams,
  signal?: AbortSignal
): Promise<GeneralLedgerReportDto> {
  const qs = buildQuery({
    accountId: params.accountId,
    fromDate: params.fromDate,
    toDate: params.toDate,
    fiscalPeriodId: params.fiscalPeriodId,
    page: params.page ?? 1,
    pageSize: params.pageSize ?? 50
  });
  return httpClient.request<GeneralLedgerReportDto>(`${REPORTS_BASE}/general-ledger${qs}`, { signal });
}

export function getTrialBalance(
  params: TrialBalanceParams,
  signal?: AbortSignal
): Promise<TrialBalanceReportDto> {
  const qs = buildQuery({
    fromDate: params.fromDate,
    toDate: params.toDate,
    fiscalPeriodId: params.fiscalPeriodId,
    includeZeroBalances: params.includeZeroBalances ?? false
  });
  return httpClient.request<TrialBalanceReportDto>(`${REPORTS_BASE}/trial-balance${qs}`, { signal });
}
