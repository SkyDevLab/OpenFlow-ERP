import { useState } from 'react';
import { Link } from 'react-router-dom';
import { EmptyState } from '../../../components/EmptyState';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import { formatCurrency } from '../../inventory/inventoryFormatters';
import {
  useReportingFiscalPeriodsQuery,
  useTrialBalanceQuery
} from '../hooks/useFinancialReporting';
import { cellStyle, getErrorMessage, inputStyle, labelStyle, numCellStyle } from '../ui';

export function TrialBalancePage() {
  const [fiscalPeriodId, setFiscalPeriodId] = useState('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [includeZeroBalances, setIncludeZeroBalances] = useState(false);

  const periodsQuery = useReportingFiscalPeriodsQuery();
  const tbQuery = useTrialBalanceQuery({
    fiscalPeriodId: fiscalPeriodId || undefined,
    fromDate: fromDate || undefined,
    toDate: toDate || undefined,
    includeZeroBalances
  });

  const hasActiveFilters = Boolean(fiscalPeriodId || fromDate || toDate || includeZeroBalances);

  const handleClearFilters = () => {
    setFiscalPeriodId('');
    setFromDate('');
    setToDate('');
    setIncludeZeroBalances(false);
  };

  const report = tbQuery.data;
  const rows = report?.rows ?? [];
  const currencyCode = report?.currencyCode;

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader
        title="Trial Balance"
        subtitle="Verify debit and credit equality across all general ledger accounts."
        actions={
          <div style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
            {report && (
              <span
                className="badge"
                style={{
                  background: report.isBalanced
                    ? 'var(--color-success-soft)'
                    : 'var(--color-danger-soft)',
                  color: report.isBalanced ? 'var(--color-success)' : 'var(--color-danger)',
                  border: `1px solid ${report.isBalanced ? '#bbf7d0' : '#fecaca'}`,
                  padding: '4px 10px',
                  fontSize: 13,
                  fontWeight: 600
                }}
              >
                {report.isBalanced ? 'Balanced' : 'Out of Balance'}
              </span>
            )}
            <Link to="/accounting/reports/general-ledger" className="btn">
              General Ledger
            </Link>
          </div>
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
          <label htmlFor="tb-period-filter" style={labelStyle}>
            Fiscal Period
          </label>
          <select
            id="tb-period-filter"
            value={fiscalPeriodId}
            onChange={(e) => setFiscalPeriodId(e.target.value)}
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
          <label htmlFor="tb-from-date" style={labelStyle}>
            From Date
          </label>
          <input
            id="tb-from-date"
            type="date"
            value={fromDate}
            max={toDate || undefined}
            onChange={(e) => setFromDate(e.target.value)}
            style={inputStyle}
          />
        </div>

        <div>
          <label htmlFor="tb-to-date" style={labelStyle}>
            To Date
          </label>
          <input
            id="tb-to-date"
            type="date"
            value={toDate}
            min={fromDate || undefined}
            onChange={(e) => setToDate(e.target.value)}
            style={inputStyle}
          />
        </div>

        <div style={{ display: 'flex', alignItems: 'center', gap: 8, paddingBottom: 8 }}>
          <input
            id="tb-include-zero"
            type="checkbox"
            checked={includeZeroBalances}
            onChange={(e) => setIncludeZeroBalances(e.target.checked)}
          />
          <label htmlFor="tb-include-zero" style={{ fontSize: 13, fontWeight: 500, cursor: 'pointer' }}>
            Include zero balances
          </label>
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

      {tbQuery.isLoading ? (
        <LoadingState label="Loading trial balance..." />
      ) : tbQuery.isError ? (
        <ErrorState message={getErrorMessage(tbQuery.error)} onRetry={() => tbQuery.refetch()} />
      ) : rows.length === 0 ? (
        <EmptyState
          title="No trial balance rows"
          description="Post journal entries or enable 'Include zero balances' to view accounts."
        />
      ) : (
        <div className="card" style={{ padding: 0, overflowX: 'auto' }}>
          <table style={{ width: '100%', borderCollapse: 'collapse' }}>
            <thead>
              <tr style={{ borderBottom: '1px solid var(--color-border)', textAlign: 'left' }}>
                <th style={cellStyle}>Code</th>
                <th style={cellStyle}>Account</th>
                <th style={cellStyle}>Type</th>
                <th style={{ ...cellStyle, textAlign: 'right' }}>Opening Debit</th>
                <th style={{ ...cellStyle, textAlign: 'right' }}>Opening Credit</th>
                <th style={{ ...cellStyle, textAlign: 'right' }}>Period Debit</th>
                <th style={{ ...cellStyle, textAlign: 'right' }}>Period Credit</th>
                <th style={{ ...cellStyle, textAlign: 'right' }}>Closing Debit</th>
                <th style={{ ...cellStyle, textAlign: 'right' }}>Closing Credit</th>
              </tr>
            </thead>
            <tbody>
              {rows.map((row) => (
                <tr key={row.accountId} style={{ borderBottom: '1px solid var(--color-border)' }}>
                  <td style={{ ...cellStyle, fontFamily: 'var(--font-mono)', fontWeight: 600 }}>
                    {row.accountCode}
                  </td>
                  <td style={cellStyle}>
                    <Link to={`/accounting/reports/general-ledger?accountId=${row.accountId}`}>
                      {row.accountName}
                    </Link>
                  </td>
                  <td style={{ ...cellStyle, color: 'var(--color-text-muted)' }}>
                    {row.accountType ?? row.type ?? '-'}
                  </td>
                  <td style={numCellStyle}>
                    {row.openingDebit > 0 ? formatCurrency(row.openingDebit, currencyCode) : '-'}
                  </td>
                  <td style={numCellStyle}>
                    {row.openingCredit > 0 ? formatCurrency(row.openingCredit, currencyCode) : '-'}
                  </td>
                  <td style={numCellStyle}>
                    {row.periodDebit > 0 ? formatCurrency(row.periodDebit, currencyCode) : '-'}
                  </td>
                  <td style={numCellStyle}>
                    {row.periodCredit > 0 ? formatCurrency(row.periodCredit, currencyCode) : '-'}
                  </td>
                  <td style={{ ...numCellStyle, fontWeight: 600 }}>
                    {row.closingDebit > 0 ? formatCurrency(row.closingDebit, currencyCode) : '-'}
                  </td>
                  <td style={{ ...numCellStyle, fontWeight: 600 }}>
                    {row.closingCredit > 0 ? formatCurrency(row.closingCredit, currencyCode) : '-'}
                  </td>
                </tr>
              ))}
            </tbody>
            {report && (
              <tfoot>
                <tr
                  style={{
                    borderTop: '2px solid var(--color-border)',
                    background: 'var(--color-surface-muted)',
                    fontWeight: 700
                  }}
                >
                  <td colSpan={3} style={cellStyle}>
                    Totals
                  </td>
                  <td style={numCellStyle}>
                    {formatCurrency(report.totalOpeningDebit, currencyCode)}
                  </td>
                  <td style={numCellStyle}>
                    {formatCurrency(report.totalOpeningCredit, currencyCode)}
                  </td>
                  <td style={numCellStyle}>
                    {formatCurrency(report.totalPeriodDebit, currencyCode)}
                  </td>
                  <td style={numCellStyle}>
                    {formatCurrency(report.totalPeriodCredit, currencyCode)}
                  </td>
                  <td style={numCellStyle}>
                    {formatCurrency(report.totalClosingDebit, currencyCode)}
                  </td>
                  <td style={numCellStyle}>
                    {formatCurrency(report.totalClosingCredit, currencyCode)}
                  </td>
                </tr>
              </tfoot>
            )}
          </table>
        </div>
      )}
    </div>
  );
}
