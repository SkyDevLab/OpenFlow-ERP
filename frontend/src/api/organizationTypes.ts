export interface CompanyProfileDto {
  id: string;
  legalName: string;
  tradeName: string | null;
  taxId: string | null;
  email: string | null;
  phone: string | null;
  website: string | null;
  addressLine1: string | null;
  addressLine2: string | null;
  city: string | null;
  stateOrProvince: string | null;
  postalCode: string | null;
  countryCode: string | null;
}

export interface UpsertCompanyProfileRequest {
  legalName: string;
  tradeName: string | null;
  taxId: string | null;
  email: string | null;
  phone: string | null;
  website: string | null;
  addressLine1: string | null;
  addressLine2: string | null;
  city: string | null;
  stateOrProvince: string | null;
  postalCode: string | null;
  countryCode: string | null;
}

export interface CompanySettingsDto {
  id: string;
  baseCurrencyCode: string;
  fiscalYearStartMonth: number;
  defaultTimezoneId: string;
  dateFormat: string;
  allowOptionalAdjustmentPeriod: boolean;
  isInitialized: boolean;
}

export interface UpsertCompanySettingsRequest {
  baseCurrencyCode: string;
  fiscalYearStartMonth: number;
  defaultTimezoneId: string;
  dateFormat: string;
  allowOptionalAdjustmentPeriod: boolean;
  markInitialized?: boolean;
}

export interface FiscalPeriodDto {
  id: string;
  fiscalYearId: string;
  periodNumber: number;
  name: string;
  startDate: string;
  endDate: string;
  isAdjustmentPeriod: boolean;
  status: string;
}

export interface FiscalYearDto {
  id: string;
  name: string;
  startDate: string;
  endDate: string;
  status: string;
  periods: FiscalPeriodDto[];
}

export interface CreateFiscalYearRequest {
  name: string;
  startDate: string;
  includeAdjustmentPeriod?: boolean | null;
}
