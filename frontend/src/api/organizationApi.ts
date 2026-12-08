import { httpClient } from './httpClient';
import {
  CompanyProfileDto,
  CompanySettingsDto,
  CreateFiscalYearRequest,
  FiscalPeriodDto,
  FiscalYearDto,
  UpsertCompanyProfileRequest,
  UpsertCompanySettingsRequest
} from './organizationTypes';
import { ApiError } from './types';

export async function getCompanyProfile(signal?: AbortSignal): Promise<CompanyProfileDto | null> {
  try {
    return await httpClient.request<CompanyProfileDto>('/api/organization/profile', { signal });
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) {
      return null;
    }
    throw error;
  }
}

export function upsertCompanyProfile(
  req: UpsertCompanyProfileRequest
): Promise<CompanyProfileDto> {
  return httpClient.request<CompanyProfileDto>('/api/organization/profile', {
    method: 'PUT',
    body: JSON.stringify(req)
  });
}

export async function getCompanySettings(signal?: AbortSignal): Promise<CompanySettingsDto | null> {
  try {
    return await httpClient.request<CompanySettingsDto>('/api/organization/settings', { signal });
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) {
      return null;
    }
    throw error;
  }
}

export function upsertCompanySettings(
  req: UpsertCompanySettingsRequest
): Promise<CompanySettingsDto> {
  return httpClient.request<CompanySettingsDto>('/api/organization/settings', {
    method: 'PUT',
    body: JSON.stringify(req)
  });
}

export function getFiscalYears(signal?: AbortSignal): Promise<FiscalYearDto[]> {
  return httpClient.request<FiscalYearDto[]>('/api/organization/fiscal-years', { signal });
}

export function createFiscalYear(req: CreateFiscalYearRequest): Promise<FiscalYearDto> {
  return httpClient.request<FiscalYearDto>('/api/organization/fiscal-years', {
    method: 'POST',
    body: JSON.stringify(req)
  });
}

export function closeFiscalYear(id: string): Promise<FiscalYearDto> {
  return httpClient.request<FiscalYearDto>(
    `/api/organization/fiscal-years/${encodeURIComponent(id)}/close`,
    { method: 'POST' }
  );
}

export function softCloseFiscalPeriod(id: string): Promise<FiscalPeriodDto> {
  return httpClient.request<FiscalPeriodDto>(
    `/api/organization/fiscal-periods/${encodeURIComponent(id)}/soft-close`,
    { method: 'POST' }
  );
}

export function hardCloseFiscalPeriod(id: string): Promise<FiscalPeriodDto> {
  return httpClient.request<FiscalPeriodDto>(
    `/api/organization/fiscal-periods/${encodeURIComponent(id)}/hard-close`,
    { method: 'POST' }
  );
}

export function reopenFiscalPeriod(id: string): Promise<FiscalPeriodDto> {
  return httpClient.request<FiscalPeriodDto>(
    `/api/organization/fiscal-periods/${encodeURIComponent(id)}/reopen`,
    { method: 'POST' }
  );
}
