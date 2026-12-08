import React, { useEffect, useState } from 'react';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { usePermission } from '../../../auth/usePermission';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import {
  useCompanyProfileQuery,
  useCompanySettingsQuery,
  useUpsertCompanyProfileMutation,
  useUpsertCompanySettingsMutation
} from '../hooks/useOrganization';

const inputStyle: React.CSSProperties = {
  width: '100%',
  padding: '8px 10px',
  borderRadius: 'var(--radius-sm)',
  border: '1px solid var(--color-border)',
  background: 'var(--color-surface)',
  color: 'var(--color-text)'
};

const disabledInputStyle: React.CSSProperties = {
  ...inputStyle,
  background: 'var(--color-surface-muted)',
  color: 'var(--color-text-muted)'
};

const labelStyle: React.CSSProperties = {
  display: 'block',
  fontWeight: 500,
  marginBottom: 4,
  fontSize: 13
};

const successBannerStyle: React.CSSProperties = {
  background: 'var(--color-success-soft)',
  border: '1px solid #bbf7d0',
  color: 'var(--color-success)',
  borderRadius: 'var(--radius-sm)',
  padding: '10px 12px',
  marginBottom: 14
};

const infoBannerStyle: React.CSSProperties = {
  background: 'var(--color-primary-soft)',
  border: '1px solid #bfdbfe',
  color: 'var(--color-primary)',
  borderRadius: 'var(--radius-sm)',
  padding: '10px 12px',
  marginBottom: 14,
  fontSize: 13
};

const CURRENCY_PRESETS = ['USD', 'EUR', 'INR', 'GBP', 'CAD', 'AUD', 'JPY'] as const;

const TIMEZONE_PRESETS = [
  'UTC',
  'America/New_York',
  'America/Los_Angeles',
  'Europe/London',
  'Europe/Berlin',
  'Asia/Kolkata',
  'Asia/Tokyo'
] as const;

const DATE_FORMAT_OPTIONS = ['yyyy-MM-dd', 'MM/dd/yyyy', 'dd/MM/yyyy'] as const;

const MONTH_OPTIONS = [
  { value: 1, label: '1 - January' },
  { value: 2, label: '2 - February' },
  { value: 3, label: '3 - March' },
  { value: 4, label: '4 - April' },
  { value: 5, label: '5 - May' },
  { value: 6, label: '6 - June' },
  { value: 7, label: '7 - July' },
  { value: 8, label: '8 - August' },
  { value: 9, label: '9 - September' },
  { value: 10, label: '10 - October' },
  { value: 11, label: '11 - November' },
  { value: 12, label: '12 - December' }
] as const;

function getErrorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    return error.detail || error.title || error.message;
  }
  if (error instanceof Error) {
    return error.message;
  }
  return 'An unexpected error occurred.';
}

function toNullable(value: string): string | null {
  const trimmed = value.trim();
  return trimmed ? trimmed : null;
}

export function OrganizationSettingsPage() {
  const { hasPermission } = usePermission();
  const canRead = hasPermission('organization.company.read');
  const canManage = hasPermission('organization.company.manage');

  const profileQuery = useCompanyProfileQuery(canRead);
  const settingsQuery = useCompanySettingsQuery(canRead);
  const upsertProfileMutation = useUpsertCompanyProfileMutation();
  const upsertSettingsMutation = useUpsertCompanySettingsMutation();

  // Company Profile form state
  const [legalName, setLegalName] = useState('');
  const [tradeName, setTradeName] = useState('');
  const [taxId, setTaxId] = useState('');
  const [email, setEmail] = useState('');
  const [phone, setPhone] = useState('');
  const [website, setWebsite] = useState('');
  const [addressLine1, setAddressLine1] = useState('');
  const [addressLine2, setAddressLine2] = useState('');
  const [city, setCity] = useState('');
  const [stateOrProvince, setStateOrProvince] = useState('');
  const [postalCode, setPostalCode] = useState('');
  const [countryCode, setCountryCode] = useState('');
  const [profileError, setProfileError] = useState<string | null>(null);
  const [profileSaved, setProfileSaved] = useState<string | null>(null);

  // Company Settings form state
  const [baseCurrencyCode, setBaseCurrencyCode] = useState('USD');
  const [fiscalYearStartMonth, setFiscalYearStartMonth] = useState<number>(1);
  const [defaultTimezoneId, setDefaultTimezoneId] = useState('UTC');
  const [dateFormat, setDateFormat] = useState('yyyy-MM-dd');
  const [allowOptionalAdjustmentPeriod, setAllowOptionalAdjustmentPeriod] = useState(false);
  const [markInitialized, setMarkInitialized] = useState(true);
  const [settingsError, setSettingsError] = useState<string | null>(null);
  const [settingsSaved, setSettingsSaved] = useState<string | null>(null);

  useEffect(() => {
    const p = profileQuery.data;
    if (p) {
      setLegalName(p.legalName ?? '');
      setTradeName(p.tradeName ?? '');
      setTaxId(p.taxId ?? '');
      setEmail(p.email ?? '');
      setPhone(p.phone ?? '');
      setWebsite(p.website ?? '');
      setAddressLine1(p.addressLine1 ?? '');
      setAddressLine2(p.addressLine2 ?? '');
      setCity(p.city ?? '');
      setStateOrProvince(p.stateOrProvince ?? '');
      setPostalCode(p.postalCode ?? '');
      setCountryCode(p.countryCode ?? '');
    }
  }, [profileQuery.data]);

  useEffect(() => {
    const s = settingsQuery.data;
    if (s) {
      setBaseCurrencyCode(s.baseCurrencyCode || 'USD');
      setFiscalYearStartMonth(s.fiscalYearStartMonth || 1);
      setDefaultTimezoneId(s.defaultTimezoneId || 'UTC');
      setDateFormat(s.dateFormat || 'yyyy-MM-dd');
      setAllowOptionalAdjustmentPeriod(Boolean(s.allowOptionalAdjustmentPeriod));
      setMarkInitialized(Boolean(s.isInitialized));
    }
  }, [settingsQuery.data]);

  const handleProfileSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setProfileError(null);
    setProfileSaved(null);

    const trimmedLegalName = legalName.trim();
    if (!trimmedLegalName) {
      setProfileError('Legal Name is required.');
      return;
    }

    const trimmedCountry = countryCode.trim().toUpperCase();
    if (trimmedCountry && !/^[A-Z]{2}$/.test(trimmedCountry)) {
      setProfileError('Country Code must be a 2-letter ISO code (e.g., US, IN, GB).');
      return;
    }

    try {
      await upsertProfileMutation.mutateAsync({
        legalName: trimmedLegalName,
        tradeName: toNullable(tradeName),
        taxId: toNullable(taxId),
        email: toNullable(email),
        phone: toNullable(phone),
        website: toNullable(website),
        addressLine1: toNullable(addressLine1),
        addressLine2: toNullable(addressLine2),
        city: toNullable(city),
        stateOrProvince: toNullable(stateOrProvince),
        postalCode: toNullable(postalCode),
        countryCode: trimmedCountry || null
      });
      setProfileSaved('Company profile saved successfully.');
    } catch (err) {
      setProfileError(getErrorMessage(err));
    }
  };

  const handleSettingsSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setSettingsError(null);
    setSettingsSaved(null);

    const normalizedCurrency = baseCurrencyCode.trim().toUpperCase();
    if (!/^[A-Z]{3}$/.test(normalizedCurrency)) {
      setSettingsError('Base Currency Code must be a 3-letter ISO 4217 code (e.g., USD, EUR, INR).');
      return;
    }

    const trimmedTimezone = defaultTimezoneId.trim();
    if (!trimmedTimezone) {
      setSettingsError('Default Timezone ID is required.');
      return;
    }

    if (fiscalYearStartMonth < 1 || fiscalYearStartMonth > 12) {
      setSettingsError('Fiscal Year Start Month must be between 1 and 12.');
      return;
    }

    try {
      await upsertSettingsMutation.mutateAsync({
        baseCurrencyCode: normalizedCurrency,
        fiscalYearStartMonth,
        defaultTimezoneId: trimmedTimezone,
        dateFormat: dateFormat.trim() || 'yyyy-MM-dd',
        allowOptionalAdjustmentPeriod,
        markInitialized
      });
      setSettingsSaved('Company settings saved successfully.');
    } catch (err) {
      setSettingsError(getErrorMessage(err));
    }
  };

  if (!canRead) {
    return (
      <div>
        <PageHeader
          title="Organization Settings"
          subtitle="Configure company profile, base currency, fiscal year defaults, and localization."
        />
        <ErrorState
          title="Access restricted"
          message="You do not have permission (organization.company.read) to view organization settings."
        />
      </div>
    );
  }

  const isLoading = profileQuery.isLoading || settingsQuery.isLoading;
  const activeFieldStyle = canManage ? inputStyle : disabledInputStyle;

  return (
    <div>
      <PageHeader
        title="Organization Settings"
        subtitle="Configure company profile, base currency, fiscal year defaults, and localization."
      />

      {!canManage && (
        <div style={infoBannerStyle} role="note">
          You have read-only access. Contact an administrator with{' '}
          <code>organization.company.manage</code> permission to update these settings.
        </div>
      )}

      {isLoading && <LoadingState label="Loading organization settings..." />}

      {!isLoading && profileQuery.isError && (
        <div style={{ marginBottom: 16 }}>
          <ErrorState
            title="Unable to load company profile"
            message={getErrorMessage(profileQuery.error)}
            onRetry={() => void profileQuery.refetch()}
          />
        </div>
      )}

      {!isLoading && settingsQuery.isError && (
        <div style={{ marginBottom: 16 }}>
          <ErrorState
            title="Unable to load company settings"
            message={getErrorMessage(settingsQuery.error)}
            onRetry={() => void settingsQuery.refetch()}
          />
        </div>
      )}

      {!isLoading && !profileQuery.isError && (
        <section className="card" style={{ marginBottom: 20 }}>
          <div
            style={{
              display: 'flex',
              justifyContent: 'space-between',
              alignItems: 'center',
              marginBottom: 12,
              flexWrap: 'wrap',
              gap: 8
            }}
          >
            <h2 style={{ margin: 0, fontSize: 17, fontWeight: 600 }}>Company Profile</h2>
            {profileQuery.data === null ? (
              <span className="badge">Not Created Yet</span>
            ) : (
              <span className="badge">Configured</span>
            )}
          </div>

          {profileQuery.data === null && (
            <div style={infoBannerStyle}>
              Company profile has not been created yet. Fill in the details below and save to
              initialize your organization profile.
            </div>
          )}

          {profileSaved && (
            <div style={successBannerStyle} role="status">
              {profileSaved}
            </div>
          )}

          {profileError && (
            <div className="alert-error" role="alert" style={{ marginBottom: 14 }}>
              {profileError}
            </div>
          )}

          <form onSubmit={(e) => void handleProfileSubmit(e)}>
            <div
              style={{
                display: 'grid',
                gridTemplateColumns: 'repeat(auto-fit, minmax(240px, 1fr))',
                gap: 14
              }}
            >
              <div>
                <label htmlFor="org-legal-name" style={labelStyle}>
                  Legal Name *
                </label>
                <input
                  id="org-legal-name"
                  type="text"
                  value={legalName}
                  onChange={(e) => {
                    setLegalName(e.target.value);
                    setProfileSaved(null);
                  }}
                  disabled={!canManage}
                  required
                  style={activeFieldStyle}
                  placeholder="Acme Corporation Ltd."
                />
              </div>

              <div>
                <label htmlFor="org-trade-name" style={labelStyle}>
                  Trade Name
                </label>
                <input
                  id="org-trade-name"
                  type="text"
                  value={tradeName}
                  onChange={(e) => {
                    setTradeName(e.target.value);
                    setProfileSaved(null);
                  }}
                  disabled={!canManage}
                  style={activeFieldStyle}
                  placeholder="Acme"
                />
              </div>

              <div>
                <label htmlFor="org-tax-id" style={labelStyle}>
                  Tax ID
                </label>
                <input
                  id="org-tax-id"
                  type="text"
                  value={taxId}
                  onChange={(e) => {
                    setTaxId(e.target.value);
                    setProfileSaved(null);
                  }}
                  disabled={!canManage}
                  style={activeFieldStyle}
                  placeholder="EIN / GSTIN / VAT"
                />
              </div>

              <div>
                <label htmlFor="org-email" style={labelStyle}>
                  Email
                </label>
                <input
                  id="org-email"
                  type="email"
                  value={email}
                  onChange={(e) => {
                    setEmail(e.target.value);
                    setProfileSaved(null);
                  }}
                  disabled={!canManage}
                  style={activeFieldStyle}
                  placeholder="finance@acme.com"
                />
              </div>

              <div>
                <label htmlFor="org-phone" style={labelStyle}>
                  Phone
                </label>
                <input
                  id="org-phone"
                  type="text"
                  value={phone}
                  onChange={(e) => {
                    setPhone(e.target.value);
                    setProfileSaved(null);
                  }}
                  disabled={!canManage}
                  style={activeFieldStyle}
                  placeholder="+1-555-0100"
                />
              </div>

              <div>
                <label htmlFor="org-website" style={labelStyle}>
                  Website
                </label>
                <input
                  id="org-website"
                  type="url"
                  value={website}
                  onChange={(e) => {
                    setWebsite(e.target.value);
                    setProfileSaved(null);
                  }}
                  disabled={!canManage}
                  style={activeFieldStyle}
                  placeholder="https://acme.com"
                />
              </div>

              <div>
                <label htmlFor="org-address-1" style={labelStyle}>
                  Address Line 1
                </label>
                <input
                  id="org-address-1"
                  type="text"
                  value={addressLine1}
                  onChange={(e) => {
                    setAddressLine1(e.target.value);
                    setProfileSaved(null);
                  }}
                  disabled={!canManage}
                  style={activeFieldStyle}
                  placeholder="100 Main Street"
                />
              </div>

              <div>
                <label htmlFor="org-address-2" style={labelStyle}>
                  Address Line 2
                </label>
                <input
                  id="org-address-2"
                  type="text"
                  value={addressLine2}
                  onChange={(e) => {
                    setAddressLine2(e.target.value);
                    setProfileSaved(null);
                  }}
                  disabled={!canManage}
                  style={activeFieldStyle}
                  placeholder="Suite 400"
                />
              </div>

              <div>
                <label htmlFor="org-city" style={labelStyle}>
                  City
                </label>
                <input
                  id="org-city"
                  type="text"
                  value={city}
                  onChange={(e) => {
                    setCity(e.target.value);
                    setProfileSaved(null);
                  }}
                  disabled={!canManage}
                  style={activeFieldStyle}
                />
              </div>

              <div>
                <label htmlFor="org-state" style={labelStyle}>
                  State / Province
                </label>
                <input
                  id="org-state"
                  type="text"
                  value={stateOrProvince}
                  onChange={(e) => {
                    setStateOrProvince(e.target.value);
                    setProfileSaved(null);
                  }}
                  disabled={!canManage}
                  style={activeFieldStyle}
                />
              </div>

              <div>
                <label htmlFor="org-postal" style={labelStyle}>
                  Postal Code
                </label>
                <input
                  id="org-postal"
                  type="text"
                  value={postalCode}
                  onChange={(e) => {
                    setPostalCode(e.target.value);
                    setProfileSaved(null);
                  }}
                  disabled={!canManage}
                  style={activeFieldStyle}
                />
              </div>

              <div>
                <label htmlFor="org-country" style={labelStyle}>
                  Country Code (2-letter ISO)
                </label>
                <input
                  id="org-country"
                  type="text"
                  maxLength={2}
                  value={countryCode}
                  onChange={(e) => {
                    setCountryCode(e.target.value.toUpperCase());
                    setProfileSaved(null);
                  }}
                  disabled={!canManage}
                  style={activeFieldStyle}
                  placeholder="US, IN, GB, DE"
                />
                <span style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                  ISO 3166-1 alpha-2 code (e.g., US, IN, GB).
                </span>
              </div>
            </div>

            <PermissionGate permission="organization.company.manage">
              <div style={{ marginTop: 16 }}>
                <button
                  type="submit"
                  className="btn btn-primary"
                  disabled={upsertProfileMutation.isPending}
                >
                  {upsertProfileMutation.isPending ? 'Saving Profile...' : 'Save Company Profile'}
                </button>
              </div>
            </PermissionGate>
          </form>
        </section>
      )}

      {!isLoading && !settingsQuery.isError && (
        <section className="card">
          <div
            style={{
              display: 'flex',
              justifyContent: 'space-between',
              alignItems: 'center',
              marginBottom: 12,
              flexWrap: 'wrap',
              gap: 8
            }}
          >
            <h2 style={{ margin: 0, fontSize: 17, fontWeight: 600 }}>Company Settings</h2>
            {!settingsQuery.data ? (
              <span className="badge">Not Configured</span>
            ) : (
              <span
                className="badge"
                style={
                  settingsQuery.data.isInitialized
                    ? {
                        background: 'var(--color-success-soft)',
                        color: 'var(--color-success)'
                      }
                    : {
                        background: 'var(--color-warning-soft)',
                        color: 'var(--color-warning)'
                      }
                }
              >
                {settingsQuery.data.isInitialized ? 'Initialized' : 'Pending Initialization'}
              </span>
            )}
          </div>

          {settingsQuery.data === null && (
            <div style={infoBannerStyle}>
              Company settings have not been configured yet. Review the defaults below and save to
              configure your organization settings.
            </div>
          )}

          {settingsSaved && (
            <div style={successBannerStyle} role="status">
              {settingsSaved}
            </div>
          )}

          {settingsError && (
            <div className="alert-error" role="alert" style={{ marginBottom: 14 }}>
              {settingsError}
            </div>
          )}

          <form onSubmit={(e) => void handleSettingsSubmit(e)}>
            <div
              style={{
                display: 'grid',
                gridTemplateColumns: 'repeat(auto-fit, minmax(240px, 1fr))',
                gap: 14
              }}
            >
              <div>
                <label htmlFor="org-currency" style={labelStyle}>
                  Base Currency Code (ISO 4217) *
                </label>
                <input
                  id="org-currency"
                  type="text"
                  maxLength={3}
                  list="org-currency-presets"
                  value={baseCurrencyCode}
                  onChange={(e) => {
                    setBaseCurrencyCode(e.target.value.toUpperCase());
                    setSettingsSaved(null);
                  }}
                  disabled={!canManage}
                  required
                  style={activeFieldStyle}
                  placeholder="USD"
                />
                <datalist id="org-currency-presets">
                  {CURRENCY_PRESETS.map((code) => (
                    <option key={code} value={code} />
                  ))}
                </datalist>
                <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap', marginTop: 6 }}>
                  {CURRENCY_PRESETS.slice(0, 4).map((code) => (
                    <button
                      key={code}
                      type="button"
                      className="btn"
                      disabled={!canManage}
                      onClick={() => {
                        setBaseCurrencyCode(code);
                        setSettingsSaved(null);
                      }}
                      style={{
                        padding: '2px 8px',
                        fontSize: 12,
                        borderColor:
                          baseCurrencyCode === code ? 'var(--color-primary)' : 'var(--color-border)',
                        color:
                          baseCurrencyCode === code ? 'var(--color-primary)' : 'var(--color-text)'
                      }}
                    >
                      {code}
                    </button>
                  ))}
                </div>
              </div>

              <div>
                <label htmlFor="org-fy-start-month" style={labelStyle}>
                  Fiscal Year Start Month *
                </label>
                <select
                  id="org-fy-start-month"
                  value={fiscalYearStartMonth}
                  onChange={(e) => {
                    setFiscalYearStartMonth(Number(e.target.value));
                    setSettingsSaved(null);
                  }}
                  disabled={!canManage}
                  style={activeFieldStyle}
                >
                  {MONTH_OPTIONS.map((m) => (
                    <option key={m.value} value={m.value}>
                      {m.label}
                    </option>
                  ))}
                </select>
              </div>

              <div>
                <label htmlFor="org-timezone" style={labelStyle}>
                  Default Timezone ID *
                </label>
                <input
                  id="org-timezone"
                  type="text"
                  list="org-timezone-presets"
                  value={defaultTimezoneId}
                  onChange={(e) => {
                    setDefaultTimezoneId(e.target.value);
                    setSettingsSaved(null);
                  }}
                  disabled={!canManage}
                  required
                  style={activeFieldStyle}
                  placeholder="UTC"
                />
                <datalist id="org-timezone-presets">
                  {TIMEZONE_PRESETS.map((tz) => (
                    <option key={tz} value={tz} />
                  ))}
                </datalist>
                <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap', marginTop: 6 }}>
                  {(['UTC', 'America/New_York', 'Asia/Kolkata', 'Europe/London'] as const).map(
                    (tz) => (
                      <button
                        key={tz}
                        type="button"
                        className="btn"
                        disabled={!canManage}
                        onClick={() => {
                          setDefaultTimezoneId(tz);
                          setSettingsSaved(null);
                        }}
                        style={{
                          padding: '2px 8px',
                          fontSize: 12,
                          borderColor:
                            defaultTimezoneId === tz
                              ? 'var(--color-primary)'
                              : 'var(--color-border)',
                          color:
                            defaultTimezoneId === tz
                              ? 'var(--color-primary)'
                              : 'var(--color-text)'
                        }}
                      >
                        {tz}
                      </button>
                    )
                  )}
                </div>
              </div>

              <div>
                <label htmlFor="org-date-format" style={labelStyle}>
                  Date Format *
                </label>
                <select
                  id="org-date-format"
                  value={dateFormat}
                  onChange={(e) => {
                    setDateFormat(e.target.value);
                    setSettingsSaved(null);
                  }}
                  disabled={!canManage}
                  style={activeFieldStyle}
                >
                  {DATE_FORMAT_OPTIONS.map((fmt) => (
                    <option key={fmt} value={fmt}>
                      {fmt}
                    </option>
                  ))}
                  {!DATE_FORMAT_OPTIONS.includes(
                    dateFormat as (typeof DATE_FORMAT_OPTIONS)[number]
                  ) && <option value={dateFormat}>{dateFormat}</option>}
                </select>
              </div>
            </div>

            <div style={{ display: 'flex', flexDirection: 'column', gap: 10, marginTop: 16 }}>
              <label style={{ display: 'flex', alignItems: 'center', gap: 8, cursor: canManage ? 'pointer' : 'default' }}>
                <input
                  type="checkbox"
                  checked={allowOptionalAdjustmentPeriod}
                  onChange={(e) => {
                    setAllowOptionalAdjustmentPeriod(e.target.checked);
                    setSettingsSaved(null);
                  }}
                  disabled={!canManage}
                />
                <span>Allow Optional Adjustment Period (13th period in fiscal years)</span>
              </label>

              <label style={{ display: 'flex', alignItems: 'center', gap: 8, cursor: canManage ? 'pointer' : 'default' }}>
                <input
                  type="checkbox"
                  checked={markInitialized}
                  onChange={(e) => {
                    setMarkInitialized(e.target.checked);
                    setSettingsSaved(null);
                  }}
                  disabled={!canManage}
                />
                <span>Mark Organization as Initialized</span>
              </label>
            </div>

            <PermissionGate permission="organization.company.manage">
              <div style={{ marginTop: 16 }}>
                <button
                  type="submit"
                  className="btn btn-primary"
                  disabled={upsertSettingsMutation.isPending}
                >
                  {upsertSettingsMutation.isPending
                    ? 'Saving Settings...'
                    : 'Save Company Settings'}
                </button>
              </div>
            </PermissionGate>
          </form>
        </section>
      )}
    </div>
  );
}
