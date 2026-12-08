import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  closeFiscalYear,
  createFiscalYear,
  getCompanyProfile,
  getCompanySettings,
  getFiscalYears,
  hardCloseFiscalPeriod,
  reopenFiscalPeriod,
  softCloseFiscalPeriod,
  upsertCompanyProfile,
  upsertCompanySettings
} from '../../../api/organizationApi';
import {
  CreateFiscalYearRequest,
  UpsertCompanyProfileRequest,
  UpsertCompanySettingsRequest
} from '../../../api/organizationTypes';

export const organizationKeys = {
  all: ['organization'] as const,
  profile: ['organization', 'profile'] as const,
  settings: ['organization', 'settings'] as const,
  fiscalYears: ['organization', 'fiscal-years'] as const
};

export function useCompanyProfileQuery(enabled = true) {
  return useQuery({
    queryKey: organizationKeys.profile,
    queryFn: ({ signal }) => getCompanyProfile(signal),
    enabled
  });
}

export function useUpsertCompanyProfileMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: UpsertCompanyProfileRequest) => upsertCompanyProfile(req),
    onSuccess: (data) => {
      queryClient.setQueryData(organizationKeys.profile, data);
      void queryClient.invalidateQueries({ queryKey: organizationKeys.profile });
    }
  });
}

export function useCompanySettingsQuery(enabled = true) {
  return useQuery({
    queryKey: organizationKeys.settings,
    queryFn: ({ signal }) => getCompanySettings(signal),
    enabled
  });
}

export function useUpsertCompanySettingsMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: UpsertCompanySettingsRequest) => upsertCompanySettings(req),
    onSuccess: (data) => {
      queryClient.setQueryData(organizationKeys.settings, data);
      void queryClient.invalidateQueries({ queryKey: organizationKeys.settings });
    }
  });
}

export function useFiscalYearsQuery(enabled = true) {
  return useQuery({
    queryKey: organizationKeys.fiscalYears,
    queryFn: ({ signal }) => getFiscalYears(signal),
    enabled
  });
}

export function useCreateFiscalYearMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: CreateFiscalYearRequest) => createFiscalYear(req),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: organizationKeys.fiscalYears });
    }
  });
}

export function useCloseFiscalYearMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => closeFiscalYear(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: organizationKeys.fiscalYears });
    }
  });
}

export function useSoftCloseFiscalPeriodMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => softCloseFiscalPeriod(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: organizationKeys.fiscalYears });
    }
  });
}

export function useHardCloseFiscalPeriodMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => hardCloseFiscalPeriod(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: organizationKeys.fiscalYears });
    }
  });
}

export function useReopenFiscalPeriodMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => reopenFiscalPeriod(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: organizationKeys.fiscalYears });
    }
  });
}
