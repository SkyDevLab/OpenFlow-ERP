import { useQuery } from '@tanstack/react-query';
import { getAccounts } from '../../../api/accountingApi';
import {
  GeneralLedgerParams,
  getGeneralLedger,
  getTrialBalance,
  TrialBalanceParams
} from '../../../api/financialReportingApi';
import { getFiscalYears } from '../../../api/organizationApi';
import { FiscalPeriodDto } from '../../../api/organizationTypes';

export const financialReportingKeys = {
  all: ['accounting', 'reports'] as const,
  generalLedger: (params: GeneralLedgerParams) =>
    ['accounting', 'reports', 'general-ledger', params] as const,
  trialBalance: (params: TrialBalanceParams) =>
    ['accounting', 'reports', 'trial-balance', params] as const,
  accountsForFilter: ['accounting', 'reports', 'accounts'] as const,
  fiscalYearsForFilter: ['accounting', 'reports', 'fiscal-years'] as const
};

export interface FiscalPeriodOption {
  id: string;
  label: string;
  fiscalYearName: string;
  period: FiscalPeriodDto;
}

export function useGeneralLedgerQuery(params: GeneralLedgerParams) {
  return useQuery({
    queryKey: financialReportingKeys.generalLedger(params),
    queryFn: ({ signal }) => getGeneralLedger(params, signal)
  });
}

export function useTrialBalanceQuery(params: TrialBalanceParams) {
  return useQuery({
    queryKey: financialReportingKeys.trialBalance(params),
    queryFn: ({ signal }) => getTrialBalance(params, signal)
  });
}

export function useReportingAccountsQuery() {
  return useQuery({
    queryKey: financialReportingKeys.accountsForFilter,
    queryFn: async ({ signal }) => {
      const result = await getAccounts({ page: 1, pageSize: 200 }, signal);
      return [...result.items].sort((a, b) => a.code.localeCompare(b.code));
    }
  });
}

export function useReportingFiscalPeriodsQuery() {
  return useQuery({
    queryKey: financialReportingKeys.fiscalYearsForFilter,
    queryFn: async ({ signal }): Promise<FiscalPeriodOption[]> => {
      const years = await getFiscalYears(signal);
      const options: FiscalPeriodOption[] = [];
      for (const year of years) {
        for (const period of year.periods) {
          options.push({
            id: period.id,
            label: `${year.name} · ${period.name} (${period.status})`,
            fiscalYearName: year.name,
            period
          });
        }
      }
      return options;
    }
  });
}
