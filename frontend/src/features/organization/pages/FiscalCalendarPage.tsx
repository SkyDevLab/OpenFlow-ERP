import React, { useState } from 'react';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { usePermission } from '../../../auth/usePermission';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import {
  useCloseFiscalYearMutation,
  useCreateFiscalYearMutation,
  useFiscalYearsQuery,
  useHardCloseFiscalPeriodMutation,
  useReopenFiscalPeriodMutation,
  useSoftCloseFiscalPeriodMutation
} from '../hooks/useOrganization';

const inputStyle: React.CSSProperties = {
  width: '100%',
  padding: '8px 10px',
  borderRadius: 'var(--radius-sm)',
  border: '1px solid var(--color-border)',
  background: 'var(--color-surface)',
  color: 'var(--color-text)'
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

const tableCellStyle: React.CSSProperties = {
  padding: '10px 12px',
  borderBottom: '1px solid var(--color-border)',
  textAlign: 'left',
  verticalAlign: 'middle'
};

function getErrorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    return error.detail || error.title || error.message;
  }
  if (error instanceof Error) {
    return error.message;
  }
  return 'An unexpected error occurred.';
}

function getStatusBadgeStyle(status: string): React.CSSProperties {
  switch (status) {
    case 'Open':
      return {
        background: 'var(--color-success-soft)',
        color: 'var(--color-success)'
      };
    case 'SoftClosed':
      return {
        background: 'var(--color-warning-soft)',
        color: 'var(--color-warning)'
      };
    case 'HardClosed':
    case 'Closed':
      return {
        background: 'var(--color-danger-soft)',
        color: 'var(--color-danger)'
      };
    default:
      return {};
  }
}

export function FiscalCalendarPage() {
  const { hasPermission } = usePermission();
  const canRead = hasPermission('organization.fiscal_calendar.read');

  const fiscalYearsQuery = useFiscalYearsQuery(canRead);
  const createFiscalYearMutation = useCreateFiscalYearMutation();
  const closeFiscalYearMutation = useCloseFiscalYearMutation();
  const softClosePeriodMutation = useSoftCloseFiscalPeriodMutation();
  const hardClosePeriodMutation = useHardCloseFiscalPeriodMutation();
  const reopenPeriodMutation = useReopenFiscalPeriodMutation();

  const [name, setName] = useState('');
  const [startDate, setStartDate] = useState('');
  const [includeAdjustmentPeriod, setIncludeAdjustmentPeriod] = useState(false);
  const [createError, setCreateError] = useState<string | null>(null);
  const [createSuccess, setCreateSuccess] = useState<string | null>(null);

  const [actionError, setActionError] = useState<string | null>(null);
  const [actionSuccess, setActionSuccess] = useState<string | null>(null);
  const [pendingActionId, setPendingActionId] = useState<string | null>(null);

  const handleCreateSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setCreateError(null);
    setCreateSuccess(null);

    const trimmedName = name.trim();
    if (!trimmedName || !startDate) {
      setCreateError('Fiscal year name and start date are required.');
      return;
    }

    try {
      const created = await createFiscalYearMutation.mutateAsync({
        name: trimmedName,
        startDate,
        includeAdjustmentPeriod
      });
      setName('');
      setStartDate('');
      setIncludeAdjustmentPeriod(false);
      setCreateSuccess(`Fiscal year "${created.name}" created with ${created.periods.length} periods.`);
    } catch (err) {
      setCreateError(getErrorMessage(err));
    }
  };

  const runAction = async (
    id: string,
    fn: () => Promise<unknown>,
    successMessage: string
  ) => {
    setActionError(null);
    setActionSuccess(null);
    setPendingActionId(id);
    try {
      await fn();
      setActionSuccess(successMessage);
    } catch (err) {
      setActionError(getErrorMessage(err));
    } finally {
      setPendingActionId(null);
    }
  };

  if (!canRead) {
    return (
      <div>
        <PageHeader
          title="Fiscal Calendar"
          subtitle="Manage fiscal years and accounting period close statuses."
        />
        <ErrorState
          title="Access restricted"
          message="You do not have permission (organization.fiscal_calendar.read) to view the fiscal calendar."
        />
      </div>
    );
  }

  const fiscalYears = fiscalYearsQuery.data ?? [];

  return (
    <div>
      <PageHeader
        title="Fiscal Calendar"
        subtitle="Manage fiscal years and accounting period close statuses."
      />

      <PermissionGate permission="organization.fiscal_calendar.manage">
        <section className="card" style={{ marginBottom: 20 }}>
          <h2 style={{ margin: '0 0 12px', fontSize: 17, fontWeight: 600 }}>
            Create Fiscal Year
          </h2>

          {createSuccess && (
            <div style={successBannerStyle} role="status">
              {createSuccess}
            </div>
          )}

          {createError && (
            <div className="alert-error" role="alert" style={{ marginBottom: 14 }}>
              {createError}
            </div>
          )}

          <form onSubmit={(e) => void handleCreateSubmit(e)}>
            <div
              style={{
                display: 'grid',
                gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))',
                gap: 14,
                alignItems: 'end'
              }}
            >
              <div>
                <label htmlFor="fy-name" style={labelStyle}>
                  Fiscal Year Name *
                </label>
                <input
                  id="fy-name"
                  type="text"
                  value={name}
                  onChange={(e) => {
                    setName(e.target.value);
                    setCreateSuccess(null);
                  }}
                  required
                  style={inputStyle}
                  placeholder="FY 2026"
                />
              </div>

              <div>
                <label htmlFor="fy-start-date" style={labelStyle}>
                  Start Date *
                </label>
                <input
                  id="fy-start-date"
                  type="date"
                  value={startDate}
                  onChange={(e) => {
                    setStartDate(e.target.value);
                    setCreateSuccess(null);
                  }}
                  required
                  style={inputStyle}
                />
              </div>

              <div style={{ paddingBottom: 6 }}>
                <label style={{ display: 'flex', alignItems: 'center', gap: 8, cursor: 'pointer' }}>
                  <input
                    type="checkbox"
                    checked={includeAdjustmentPeriod}
                    onChange={(e) => {
                      setIncludeAdjustmentPeriod(e.target.checked);
                      setCreateSuccess(null);
                    }}
                  />
                  <span>Include Adjustment Period</span>
                </label>
              </div>
            </div>

            <div style={{ marginTop: 14 }}>
              <button
                type="submit"
                className="btn btn-primary"
                disabled={createFiscalYearMutation.isPending}
              >
                {createFiscalYearMutation.isPending ? 'Creating...' : 'Create Fiscal Year'}
              </button>
            </div>
          </form>
        </section>
      </PermissionGate>

      {actionSuccess && (
        <div style={successBannerStyle} role="status">
          {actionSuccess}
        </div>
      )}

      {actionError && (
        <div className="alert-error" role="alert" style={{ marginBottom: 16 }}>
          {actionError}
        </div>
      )}

      {fiscalYearsQuery.isLoading && <LoadingState label="Loading fiscal years..." />}

      {fiscalYearsQuery.isError && (
        <ErrorState
          title="Unable to load fiscal calendar"
          message={getErrorMessage(fiscalYearsQuery.error)}
          onRetry={() => void fiscalYearsQuery.refetch()}
        />
      )}

      {!fiscalYearsQuery.isLoading && !fiscalYearsQuery.isError && fiscalYears.length === 0 && (
        <div className="card">
          <p style={{ margin: 0, color: 'var(--color-text-muted)' }}>
            No fiscal years have been created yet.
          </p>
        </div>
      )}

      {!fiscalYearsQuery.isLoading &&
        !fiscalYearsQuery.isError &&
        fiscalYears.map((year) => {
          const isYearClosed = year.status === 'Closed' || year.status === 'HardClosed';
          const isYearBusy = pendingActionId === year.id;

          return (
            <section key={year.id} className="card" style={{ marginBottom: 20 }}>
              <div
                style={{
                  display: 'flex',
                  justifyContent: 'space-between',
                  alignItems: 'center',
                  gap: 12,
                  flexWrap: 'wrap',
                  marginBottom: 14
                }}
              >
                <div>
                  <div style={{ display: 'flex', alignItems: 'center', gap: 10, flexWrap: 'wrap' }}>
                    <h2 style={{ margin: 0, fontSize: 17, fontWeight: 600 }}>{year.name}</h2>
                    <span className="badge" style={getStatusBadgeStyle(year.status)}>
                      {year.status}
                    </span>
                  </div>
                  <div style={{ fontSize: 13, color: 'var(--color-text-muted)', marginTop: 4 }}>
                    {year.startDate} to {year.endDate} ({year.periods.length} periods)
                  </div>
                </div>

                <PermissionGate permission="organization.fiscal_calendar.manage">
                  <button
                    type="button"
                    className="btn"
                    disabled={isYearClosed || isYearBusy || pendingActionId !== null}
                    onClick={() =>
                      void runAction(
                        year.id,
                        () => closeFiscalYearMutation.mutateAsync(year.id),
                        `Fiscal year "${year.name}" closed.`
                      )
                    }
                  >
                    {isYearBusy ? 'Closing...' : 'Close Fiscal Year'}
                  </button>
                </PermissionGate>
              </div>

              {year.periods.length === 0 ? (
                <p style={{ margin: 0, color: 'var(--color-text-muted)' }}>
                  No periods found for this fiscal year.
                </p>
              ) : (
                <div style={{ overflowX: 'auto' }}>
                  <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: 13 }}>
                    <thead>
                      <tr style={{ background: 'var(--color-surface-muted)' }}>
                        <th style={tableCellStyle}>#</th>
                        <th style={tableCellStyle}>Name</th>
                        <th style={tableCellStyle}>Start Date</th>
                        <th style={tableCellStyle}>End Date</th>
                        <th style={tableCellStyle}>Type</th>
                        <th style={tableCellStyle}>Status</th>
                        <PermissionGate permission="organization.fiscal_calendar.manage">
                          <th style={tableCellStyle}>Actions</th>
                        </PermissionGate>
                      </tr>
                    </thead>
                    <tbody>
                      {year.periods.map((period) => {
                        const isPeriodBusy = pendingActionId === period.id;
                        const canSoftClose = period.status === 'Open';
                        const canHardClose =
                          period.status === 'Open' || period.status === 'SoftClosed';
                        const canReopen = period.status === 'SoftClosed';

                        return (
                          <tr key={period.id}>
                            <td style={tableCellStyle}>{period.periodNumber}</td>
                            <td style={{ ...tableCellStyle, fontWeight: 500 }}>{period.name}</td>
                            <td style={tableCellStyle}>{period.startDate}</td>
                            <td style={tableCellStyle}>{period.endDate}</td>
                            <td style={tableCellStyle}>
                              {period.isAdjustmentPeriod ? (
                                <span
                                  className="badge"
                                  style={{
                                    background: 'var(--color-primary-soft)',
                                    color: 'var(--color-primary)'
                                  }}
                                >
                                  Adjustment
                                </span>
                              ) : (
                                <span style={{ color: 'var(--color-text-muted)' }}>Regular</span>
                              )}
                            </td>
                            <td style={tableCellStyle}>
                              <span className="badge" style={getStatusBadgeStyle(period.status)}>
                                {period.status}
                              </span>
                            </td>
                            <PermissionGate permission="organization.fiscal_calendar.manage">
                              <td style={tableCellStyle}>
                                <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
                                  <button
                                    type="button"
                                    className="btn"
                                    style={{ padding: '4px 10px', fontSize: 12 }}
                                    disabled={
                                      !canSoftClose || isPeriodBusy || pendingActionId !== null
                                    }
                                    onClick={() =>
                                      void runAction(
                                        period.id,
                                        () => softClosePeriodMutation.mutateAsync(period.id),
                                        `Period "${period.name}" soft-closed.`
                                      )
                                    }
                                  >
                                    Soft Close
                                  </button>
                                  <button
                                    type="button"
                                    className="btn"
                                    style={{ padding: '4px 10px', fontSize: 12 }}
                                    disabled={
                                      !canHardClose || isPeriodBusy || pendingActionId !== null
                                    }
                                    onClick={() =>
                                      void runAction(
                                        period.id,
                                        () => hardClosePeriodMutation.mutateAsync(period.id),
                                        `Period "${period.name}" hard-closed.`
                                      )
                                    }
                                  >
                                    Hard Close
                                  </button>
                                  <button
                                    type="button"
                                    className="btn"
                                    style={{ padding: '4px 10px', fontSize: 12 }}
                                    disabled={
                                      !canReopen || isPeriodBusy || pendingActionId !== null
                                    }
                                    onClick={() =>
                                      void runAction(
                                        period.id,
                                        () => reopenPeriodMutation.mutateAsync(period.id),
                                        `Period "${period.name}" reopened.`
                                      )
                                    }
                                  >
                                    Reopen
                                  </button>
                                </div>
                              </td>
                            </PermissionGate>
                          </tr>
                        );
                      })}
                    </tbody>
                  </table>
                </div>
              )}
            </section>
          );
        })}
    </div>
  );
}
