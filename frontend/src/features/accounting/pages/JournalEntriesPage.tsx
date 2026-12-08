import { useState } from 'react';
import { Link } from 'react-router-dom';
import { JournalStatus } from '../../../api/accountingApi';
import { PermissionGate } from '../../../auth/PermissionGate';
import { DocumentStatusBadge } from '../../../components/documents/DocumentStatusBadge';
import { EmptyState } from '../../../components/EmptyState';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import { formatCurrency } from '../../inventory/inventoryFormatters';
import { useJournalsQuery } from '../hooks/useAccounting';
import { cellStyle, formatDate, getErrorMessage, inputStyle, numCellStyle } from '../ui';

const STATUSES: JournalStatus[] = ['Draft', 'Submitted', 'Posted', 'Reversed'];

export function JournalEntriesPage() {
  const [search, setSearch] = useState('');
  const [status, setStatus] = useState<JournalStatus | ''>('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [page, setPage] = useState(1);
  const pageSize = 20;

  const journalsQuery = useJournalsQuery({
    search: search.trim() || undefined,
    status: status || undefined,
    fromDate: fromDate || undefined,
    toDate: toDate || undefined,
    page,
    pageSize
  });

  const totalCount = journalsQuery.data?.totalCount ?? 0;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader
        title="Journal Entries"
        subtitle="Record, submit, post and reverse general ledger journals."
        actions={
          <PermissionGate permission="accounting.journals.manage">
            <Link to="/accounting/journals/new" className="btn btn-primary">
              + New Journal
            </Link>
          </PermissionGate>
        }
      />

      <div className="card" style={{ display: 'flex', gap: 12, flexWrap: 'wrap', alignItems: 'center' }}>
        <input
          type="search"
          aria-label="Search journals"
          placeholder="Search by number, description, or reference..."
          value={search}
          onChange={(e) => {
            setSearch(e.target.value);
            setPage(1);
          }}
          style={{ ...inputStyle, maxWidth: 320 }}
        />
        <select
          aria-label="Filter by status"
          value={status}
          onChange={(e) => {
            setStatus(e.target.value as JournalStatus | '');
            setPage(1);
          }}
          style={{ ...inputStyle, maxWidth: 160 }}
        >
          <option value="">All statuses</option>
          {STATUSES.map((s) => (
            <option key={s} value={s}>{s}</option>
          ))}
        </select>
        <label style={{ fontSize: 13, display: 'flex', alignItems: 'center', gap: 6 }}>
          From
          <input
            type="date"
            value={fromDate}
            max={toDate || undefined}
            onChange={(e) => {
              setFromDate(e.target.value);
              setPage(1);
            }}
            style={{ ...inputStyle, width: 'auto' }}
          />
        </label>
        <label style={{ fontSize: 13, display: 'flex', alignItems: 'center', gap: 6 }}>
          To
          <input
            type="date"
            value={toDate}
            min={fromDate || undefined}
            onChange={(e) => {
              setToDate(e.target.value);
              setPage(1);
            }}
            style={{ ...inputStyle, width: 'auto' }}
          />
        </label>
      </div>

      {journalsQuery.isLoading ? (
        <LoadingState label="Loading journal entries..." />
      ) : journalsQuery.isError ? (
        <ErrorState message={getErrorMessage(journalsQuery.error)} onRetry={() => journalsQuery.refetch()} />
      ) : (journalsQuery.data?.items.length ?? 0) === 0 ? (
        <EmptyState
          title="No journal entries found"
          description="Create a journal entry or adjust the filters."
        />
      ) : (
        <div className="card" style={{ padding: 0, overflowX: 'auto' }}>
          <table style={{ width: '100%', borderCollapse: 'collapse' }}>
            <thead>
              <tr style={{ borderBottom: '1px solid var(--color-border)', textAlign: 'left' }}>
                <th style={cellStyle}>Number</th>
                <th style={cellStyle}>Date</th>
                <th style={cellStyle}>Description</th>
                <th style={cellStyle}>Reference</th>
                <th style={cellStyle}>Status</th>
                <th style={{ ...cellStyle, textAlign: 'right' }}>Debit</th>
                <th style={{ ...cellStyle, textAlign: 'right' }}>Credit</th>
              </tr>
            </thead>
            <tbody>
              {journalsQuery.data!.items.map((j) => (
                <tr key={j.id} style={{ borderBottom: '1px solid var(--color-border)' }}>
                  <td style={{ ...cellStyle, fontFamily: 'var(--font-mono)', fontWeight: 600 }}>
                    <Link to={`/accounting/journals/${j.id}`}>{j.journalNumber}</Link>
                  </td>
                  <td style={cellStyle}>{formatDate(j.entryDate)}</td>
                  <td style={cellStyle}>{j.description}</td>
                  <td style={{ ...cellStyle, color: 'var(--color-text-muted)' }}>{j.referenceNumber || '-'}</td>
                  <td style={cellStyle}><DocumentStatusBadge status={j.status} /></td>
                  <td style={numCellStyle}>{formatCurrency(j.totalDebit, j.currencyCode)}</td>
                  <td style={numCellStyle}>{formatCurrency(j.totalCredit, j.currencyCode)}</td>
                </tr>
              ))}
            </tbody>
          </table>

          {totalPages > 1 && (
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', padding: '10px 14px' }}>
              <span style={{ color: 'var(--color-text-muted)', fontSize: 13 }}>
                Page {page} of {totalPages} ({totalCount} total)
              </span>
              <div style={{ display: 'flex', gap: 8 }}>
                <button type="button" className="btn" disabled={page <= 1} onClick={() => setPage((p) => Math.max(1, p - 1))}>
                  Previous
                </button>
                <button type="button" className="btn" disabled={page >= totalPages} onClick={() => setPage((p) => p + 1)}>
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
