import React, { useEffect, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { EmptyState } from '../../../components/EmptyState';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import { formatCurrency } from '../../inventory/inventoryFormatters';
import {
  useGeneralLedgerQuery,
  useReportingAccountsQuery,
  useReportingFiscalPeriodsQuery
} from '../hooks/useFinancialReporting';
import { cellStyle, formatDate, getErrorMessage, inputStyle, labelStyle, numCellStyle } from '../ui';

const kpiCardStyle: React.CSSProperties = {
  display: 'flex',
  flexDirection: 'column',
  gap: 4
};

const kpiLabelStyle: React.CSSProperties = {
  fontSize: 12,
  fontWeight: 500,
  color: 'var(--color-text-muted)',
  textTransform: 'uppercase',
  letterSpacing: '0.03em'
};

const kpiValueStyle: React.CSSProperties = {
  fontSize: 20,
  fontWeight: 700,
  fontVariantNumeric: 'tabular-nums'
};

export function GeneralLedgerPage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const [accountId, setAccountId] = useState(() => searchParams.get('accountId') ?? '');
  const [fiscalPeriodId, setFiscalPeriodId] = useState(() => searchParams.get('fiscalPeriodId') ?? '');
  const [fromDate, setFromDate] = useState(() => searchParams.get('fromDate') ?? '');
  const [toDate, setToDate] = useState(() => searchParams.get('toDate') ?? '');
  const [page, setPage] = useState(1);
  const pageSize = 50;

  useEffect(() => {
    const urlAccountId = searchParams.get('accountId') ?? '';
    const urlFiscalPeriodId = searchParams.get('fiscalPeriodId') ?? '';
    const urlFromDate = searchParams.get('fromDate') ?? '';
    const urlToDate = searchParams.get('toDate') ?? '';
    setAccountId(urlAccountId);
    setFiscalPeriodId(urlFiscalPeriodId);
    setFromDate(urlFromDate);
    setToDate(urlToDate);
    setPage(1);
  }, [searchParams]);

  const accountsQuery = useReportingAccountsQuery();
  const periodsQuery = useReportingFiscalPeriodsQuery();

  const glQuery = useGeneralLedgerQuery({
    accountId: accountId || undefined,
    fiscalPeriodId: fiscalPeriodId || undefined,
    fromDate: fromDate || undefined,
    toDate: toDate || undefined,
    page,
    pageSize
  });

  const hasActiveFilters = Boolean(accountId || fiscalPeriodId || fromDate || toDate);

  const handleClearFilters = () => {
    setAccountId('');
    setFiscalPeriodId('');
    setFromDate('');
    setToDate('');
    setPage(1);
    if (searchParams.toString()) {
      setSearchParams({});
    }
  };

  const report = glQuery.data;
  const lines = report?.lines.items ?? [];
  const totalCount = report?.lines.totalCount ?? 0;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));
  const currencyCode = report?.currencyCode;

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader
        title="General Ledger"
        subtitle={
          report?.accountCode && report?.accountName
            ? `${report.accountCode} · ${report.accountName}${report.normalBalance ? ` (${report.normalBalance} normal)` : ''}`
            : 'Inspect posted ledger activity, running balances, and source documents.'
        }
        actions={
          <Link to="/accounting/reports/trial-balance" className="btn">
            Trial Balance
          </Link>
        }
      />

      <div
        className="card"
        style={{
          display: 'grid',
          gridTemplateColumns: 'repeat(auto-fit, minmax(180px, 1fr))',
          gap: 12,
          alignItems: 'end'
        }}
      >
        <div>
          <label htmlFor="gl-account-filter" style={labelStyle}>
            Account
          </label>
          <select
            id="gl-account-filter"
            value={accountId}
            onChange={(e) => {
              setAccountId(e.target.value);
              setPage(1);
            }}
            style={inputStyle}
          >
            <option value="">All accounts</option>
            {(accountsQuery.data ?? []).map((acc) => (
              <option key={acc.id} value={acc.id}>
                {acc.code} · {acc.name}
              </option>
            ))}
          </select>
        </div>

        <div>
          <label htmlFor="gl-period-filter" style={labelStyle}>
            Fiscal Period
          </label>
          <select
            id="gl-period-filter"
            value={fiscalPeriodId}
            onChange={(e) => {
              setFiscalPeriodId(e.target.value);
              setPage(1);
            }}
            style={inputStyle}
          >
            <option value="">All periods</option>
            {(periodsQuery.data ?? []).map((opt) => (
              <option key={opt.id} value={opt.id}>
                {opt.label}
              </option>
            ))}
          </select>
        </div>

        <div>
          <label htmlFor="gl-from-date" style={labelStyle}>
            From Date
          </label>
          <input
            id="gl-from-date"
            type="date"
            value={fromDate}
            max={toDate || undefined}
            onChange={(e) => {
              setFromDate(e.target.value);
              setPage(1);
            }}
            style={inputStyle}
          />
        </div>

        <div>
          <label htmlFor="gl-to-date" style={labelStyle}>
            To Date
          </label>
          <input
            id="gl-to-date"
            type="date"
            value={toDate}
            min={fromDate || undefined}
            onChange={(e) => {
              setToDate(e.target.value);
              setPage(1);
            }}
            style={inputStyle}
          />
        </div>

        <div style={{ display: 'flex', justifyContent: 'flex-end' }}>
          <button
            type="button"
            className="btn"
            disabled={!hasActiveFilters}
            onClick={handleClearFilters}
          >
            Clear Filters
          </button>
        </div>
      </div>

      {report && (
        <div
          style={{
            display: 'grid',
            gridTemplateColumns: 'repeat(auto-fit, minmax(180px, 1fr))',
            gap: 12
          }}
        >
          <div className="card" style={kpiCardStyle}>
            <span style={kpiLabelStyle}>Opening Balance</span>
            <span style={kpiValueStyle}>{formatCurrency(report.openingBalance, currencyCode)}</span>
          </div>
          <div className="card" style={kpiCardStyle}>
            <span style={kpiLabelStyle}>Total Debit</span>
            <span style={kpiValueStyle}>{formatCurrency(report.totalDebit, currencyCode)}</span>
          </div>
          <div className="card" style={kpiCardStyle}>
            <span style={kpiLabelStyle}>Total Credit</span>
            <span style={kpiValueStyle}>{formatCurrency(report.totalCredit, currencyCode)}</span>
          </div>
          <div className="card" style={kpiCardStyle}>
            <span style={kpiLabelStyle}>Closing Balance</span>
            <span style={kpiValueStyle}>{formatCurrency(report.closingBalance, currencyCode)}</span>
          </div>
        </div>
      )}

      {glQuery.isLoading ? (
        <LoadingState label="Loading general ledger..." />
      ) : glQuery.isError ? (
        <ErrorState message={getErrorMessage(glQuery.error)} onRetry={() => glQuery.refetch()} />
      ) : lines.length === 0 ? (
        <EmptyState
          title="No ledger entries found"
          description="Post journal entries or adjust the account, period, or date filters."
        />
      ) : (
        <div className="card" style={{ padding: 0, overflowX: 'auto' }}>
          <table style={{ width: '100%', borderCollapse: 'collapse' }}>
            <thead>
              <tr style={{ borderBottom: '1px solid var(--color-border)', textAlign: 'left' }}>
                <th style={cellStyle}>Entry Date</th>
                <th style={cellStyle}>Journal #</th>
                <th style={cellStyle}>Account</th>
                <th style={cellStyle}>Source Module / Doc</th>
                <th style={cellStyle}>Reference</th>
                <th style={cellStyle}>Description</th>
                <th style={{ ...cellStyle, textAlign: 'right' }}>Debit</th>
                <th style={{ ...cellStyle, textAlign: 'right' }}>Credit</th>
                <th style={{ ...cellStyle, textAlign: 'right' }}>Running Balance</th>
              </tr>
            </thead>
            <tbody>
              {lines.map((line, index) => {
                const sourceText = [line.sourceModule, line.sourceDocumentType]
                  .filter(Boolean)
                  .join(' · ');
                return (
                  <tr
                    key={`${line.journalEntryId}-${line.accountId}-${index}`}
                    style={{ borderBottom: '1px solid var(--color-border)' }}
                  >
                    <td style={cellStyle}>{formatDate(line.entryDate)}</td>
                    <td style={{ ...cellStyle, fontFamily: 'var(--font-mono)', fontWeight: 600 }}>
                      <Link to={`/accounting/journals/${line.journalEntryId}`}>
                        {line.journalNumber}
                      </Link>
                    </td>
                    <td style={cellStyle}>
                      <span style={{ fontFamily: 'var(--font-mono)', marginRight: 6 }}>
                        {line.accountCode}
                      </span>
                      <span>{line.accountName}</span>
                    </td>
                    <td style={{ ...cellStyle, color: 'var(--color-text-muted)' }}>
                      {sourceText || '-'}
                    </td>
                    <td style={{ ...cellStyle, color: 'var(--color-text-muted)' }}>
                      {line.referenceNumber || '-'}
                    </td>
                    <td style={cellStyle}>{line.lineDescription || line.description || '-'}</td>
                    <td style={numCellStyle}>
                      {line.debit > 0 ? formatCurrency(line.debit, currencyCode) : '-'}
                    </td>
                    <td style={numCellStyle}>
                      {line.credit > 0 ? formatCurrency(line.credit, currencyCode) : '-'}
                    </td>
                    <td style={{ ...numCellStyle, fontWeight: 600 }}>
                      {formatCurrency(line.runningBalance, currencyCode)}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>

          {totalPages > 1 && (
            <div
              style={{
                display: 'flex',
                justifyContent: 'space-between',
                alignItems: 'center',
                padding: '10px 14px',
                borderTop: '1px solid var(--color-border)'
              }}
            >
              <span style={{ color: 'var(--color-text-muted)', fontSize: 13 }}>
                Page {page} of {totalPages} ({totalCount} total)
              </span>
              <div style={{ display: 'flex', gap: 8 }}>
                <button
                  type="button"
                  className="btn"
                  disabled={page <= 1}
                  onClick={() => setPage((p) => Math.max(1, p - 1))}
                >
                  Previous
                </button>
                <button
                  type="button"
                  className="btn"
                  disabled={page >= totalPages}
                  onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
                >
                  Next
                </button>
              </div>
            </div>
          )}
        </div>
      )}
    </div>
  );
}
