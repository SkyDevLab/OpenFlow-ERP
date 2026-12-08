import React, { useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { usePermission } from '../../../auth/usePermission';
import { DocumentStatusBadge } from '../../../components/documents/DocumentStatusBadge';
import {
  DocumentTransitionAction,
  DocumentTransitionBar
} from '../../../components/documents/DocumentTransitionBar';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import { formatCurrency, formatDateTime } from '../../inventory/inventoryFormatters';
import {
  useDeleteJournalMutation,
  useJournalDetailQuery,
  useJournalTransitionMutation,
  useReverseJournalMutation
} from '../hooks/useAccounting';
import { cellStyle, formatDate, getErrorMessage, inputStyle, labelStyle, numCellStyle, todayIso } from '../ui';

export function JournalEntryDetailPage() {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const { hasPermission } = usePermission();
  const canManage = hasPermission('accounting.journals.manage');
  const canPost = hasPermission('accounting.journals.post');
  const canReverse = hasPermission('accounting.journals.reverse');

  const journalQuery = useJournalDetailQuery(id);
  const transitionMutation = useJournalTransitionMutation();
  const deleteMutation = useDeleteJournalMutation();
  const reverseMutation = useReverseJournalMutation();

  const [actionError, setActionError] = useState<string | null>(null);
  const [showReverse, setShowReverse] = useState(false);
  const [reversalDate, setReversalDate] = useState(todayIso());
  const [reason, setReason] = useState('');

  if (journalQuery.isLoading) {
    return <LoadingState label="Loading journal entry..." />;
  }
  if (journalQuery.isError || !journalQuery.data) {
    return (
      <ErrorState
        message={journalQuery.error ? getErrorMessage(journalQuery.error) : 'Journal entry not found.'}
        onRetry={() => journalQuery.refetch()}
      />
    );
  }

  const journal = journalQuery.data;
  const runTransition = async (action: 'submit' | 'revert' | 'post') => {
    setActionError(null);
    try {
      await transitionMutation.mutateAsync({ id: journal.id, action });
    } catch (err) {
      setActionError(getErrorMessage(err));
    }
  };

  const actions: DocumentTransitionAction[] = [];
  const busy = transitionMutation.isPending || deleteMutation.isPending || reverseMutation.isPending;

  if (journal.status === 'Draft') {
    if (canManage) {
      actions.push({ label: 'Edit', disabled: busy, onClick: () => navigate(`/accounting/journals/${journal.id}/edit`) });
      actions.push({
        label: deleteMutation.isPending ? 'Deleting...' : 'Delete',
        disabled: busy,
        confirmMessage: `Delete draft journal ${journal.journalNumber}?`,
        onClick: async () => {
          setActionError(null);
          try {
            await deleteMutation.mutateAsync(journal.id);
            navigate('/accounting/journals');
          } catch (err) {
            setActionError(getErrorMessage(err));
          }
        }
      });
    }
    if (canPost) {
      actions.unshift({ label: 'Submit', variant: 'primary', disabled: busy, onClick: () => runTransition('submit') });
    }
  }
  if (journal.status === 'Submitted' && canPost) {
    actions.push({ label: 'Post', variant: 'primary', disabled: busy, confirmMessage: `Post journal ${journal.journalNumber}? Posted journals cannot be edited.`, onClick: () => runTransition('post') });
    actions.push({ label: 'Revert to Draft', disabled: busy, onClick: () => runTransition('revert') });
  }
  if (journal.status === 'Posted' && canReverse) {
    actions.push({ label: 'Reverse', disabled: busy, onClick: () => setShowReverse((v) => !v) });
  }

  const handleReverse = async (e: React.FormEvent) => {
    e.preventDefault();
    setActionError(null);
    try {
      const reversal = await reverseMutation.mutateAsync({
        id: journal.id,
        req: { reversalDate: reversalDate || null, reason: reason.trim() || null }
      });
      setShowReverse(false);
      navigate(`/accounting/journals/${reversal.id}`);
    } catch (err) {
      setActionError(getErrorMessage(err));
    }
  };

  const fieldLabel: React.CSSProperties = { fontSize: 12, color: 'var(--color-text-muted)' };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader title={`Journal ${journal.journalNumber}`} subtitle={journal.description} />

      <div className="card" style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 12, flexWrap: 'wrap' }}>
          <div style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
            <span style={{ fontSize: 18, fontWeight: 700, fontFamily: 'var(--font-mono)' }}>{journal.journalNumber}</span>
            <DocumentStatusBadge status={journal.status} />
          </div>
          <Link to="/accounting/journals" className="btn">← Back to Journal Entries</Link>
        </div>
        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(160px, 1fr))', gap: 12 }}>
          <div><div style={fieldLabel}>Entry Date</div><div style={{ fontWeight: 500 }}>{formatDate(journal.entryDate)}</div></div>
          <div><div style={fieldLabel}>Currency</div><div style={{ fontWeight: 500 }}>{journal.currencyCode}</div></div>
          <div><div style={fieldLabel}>Reference</div><div style={{ fontWeight: 500 }}>{journal.referenceNumber || '-'}</div></div>
          {journal.sourceModule && (
            <div><div style={fieldLabel}>Source</div><div style={{ fontWeight: 500 }}>{journal.sourceModule}</div></div>
          )}
          <div><div style={fieldLabel}>Posted At</div><div style={{ fontWeight: 500 }}>{formatDateTime(journal.postedAtUtc)}</div></div>
          {journal.reversesJournalId && (
            <div>
              <div style={fieldLabel}>Reverses</div>
              <Link to={`/accounting/journals/${journal.reversesJournalId}`}>View original journal</Link>
            </div>
          )}
          {journal.reversedByJournalId && (
            <div>
              <div style={fieldLabel}>Reversed By</div>
              <Link to={`/accounting/journals/${journal.reversedByJournalId}`}>View reversal journal</Link>
            </div>
          )}
        </div>
      </div>

      {actionError && <div className="alert-error">{actionError}</div>}

      <DocumentTransitionBar actions={actions} />

      {showReverse && (
        <form className="card" onSubmit={handleReverse} style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
          <div style={{ fontWeight: 600 }}>Reverse Journal</div>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', gap: 12 }}>
            <div>
              <label style={labelStyle} htmlFor="rev-date">Reversal Date</label>
              <input id="rev-date" type="date" style={inputStyle} value={reversalDate} onChange={(e) => setReversalDate(e.target.value)} />
            </div>
            <div>
              <label style={labelStyle} htmlFor="rev-reason">Reason</label>
              <input id="rev-reason" style={inputStyle} value={reason} onChange={(e) => setReason(e.target.value)} />
            </div>
          </div>
          <div style={{ display: 'flex', gap: 8 }}>
            <button type="submit" className="btn btn-primary" disabled={reverseMutation.isPending}>
              {reverseMutation.isPending ? 'Reversing...' : 'Confirm Reversal'}
            </button>
            <button type="button" className="btn" onClick={() => setShowReverse(false)}>Cancel</button>
          </div>
        </form>
      )}

      <div className="card" style={{ padding: 0, overflowX: 'auto' }}>
        <div style={{ padding: '12px 14px', fontWeight: 600, borderBottom: '1px solid var(--color-border)' }}>
          Journal Lines
        </div>
        <table style={{ width: '100%', borderCollapse: 'collapse' }}>
          <thead>
            <tr style={{ borderBottom: '1px solid var(--color-border)', textAlign: 'left' }}>
              <th style={cellStyle}>#</th>
              <th style={cellStyle}>Account</th>
              <th style={cellStyle}>Description</th>
              <th style={{ ...cellStyle, textAlign: 'right' }}>Debit</th>
              <th style={{ ...cellStyle, textAlign: 'right' }}>Credit</th>
            </tr>
          </thead>
          <tbody>
            {journal.lines.map((line) => (
              <tr key={line.id} style={{ borderBottom: '1px solid var(--color-border)' }}>
                <td style={cellStyle}>{line.lineNumber}</td>
                <td style={cellStyle}>
                  <span style={{ fontFamily: 'var(--font-mono)', fontWeight: 600 }}>{line.accountCode}</span> — {line.accountName}
                </td>
                <td style={{ ...cellStyle, color: 'var(--color-text-muted)' }}>{line.description || '-'}</td>
                <td style={numCellStyle}>{line.debit > 0 ? formatCurrency(line.debit, journal.currencyCode) : ''}</td>
                <td style={numCellStyle}>{line.credit > 0 ? formatCurrency(line.credit, journal.currencyCode) : ''}</td>
              </tr>
            ))}
          </tbody>
          <tfoot>
            <tr style={{ fontWeight: 700 }}>
              <td style={cellStyle} colSpan={3}>Totals</td>
              <td style={numCellStyle}>{formatCurrency(journal.totalDebit, journal.currencyCode)}</td>
              <td style={numCellStyle}>{formatCurrency(journal.totalCredit, journal.currencyCode)}</td>
            </tr>
          </tfoot>
        </table>
      </div>
    </div>
  );
}
