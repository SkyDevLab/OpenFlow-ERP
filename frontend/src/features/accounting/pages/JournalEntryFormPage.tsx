import React, { useEffect, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import { formatCurrency } from '../../inventory/inventoryFormatters';
import { useCompanySettingsQuery } from '../../organization/hooks/useOrganization';
import {
  buildJournalRequest,
  computeJournalTotals,
  isBlankLine,
  JournalLineDraft,
  validateJournalForm,
  validatePostable
} from '../journalMath';
import {
  useCreateJournalMutation,
  useJournalDetailQuery,
  usePostableAccountsQuery,
  useUpdateJournalMutation
} from '../hooks/useAccounting';
import { getErrorMessage, inputStyle, labelStyle, todayIso } from '../ui';

let lineKeySeed = 0;
function newLine(partial: Partial<JournalLineDraft> = {}): JournalLineDraft {
  lineKeySeed += 1;
  return { key: `line-${lineKeySeed}`, accountId: '', description: '', debit: '', credit: '', ...partial };
}

export function JournalEntryFormPage() {
  const { id } = useParams<{ id: string }>();
  const isEdit = Boolean(id);
  const navigate = useNavigate();

  const journalQuery = useJournalDetailQuery(id);
  const accountsQuery = usePostableAccountsQuery();
  const settingsQuery = useCompanySettingsQuery(!isEdit);
  const createMutation = useCreateJournalMutation();
  const updateMutation = useUpdateJournalMutation(id ?? '');

  const [entryDate, setEntryDate] = useState(todayIso());
  const [description, setDescription] = useState('');
  const [referenceNumber, setReferenceNumber] = useState('');
  const [lines, setLines] = useState<JournalLineDraft[]>(() => [newLine(), newLine()]);
  const [errors, setErrors] = useState<string[]>([]);
  const [loadedId, setLoadedId] = useState<string | null>(null);

  const journal = journalQuery.data;
  useEffect(() => {
    if (!journal || loadedId === journal.id) return;
    setLoadedId(journal.id);
    setEntryDate(journal.entryDate);
    setDescription(journal.description);
    setReferenceNumber(journal.referenceNumber ?? '');
    const loaded = journal.lines.map((l) =>
      newLine({
        accountId: l.accountId,
        description: l.description ?? '',
        debit: l.debit > 0 ? String(l.debit) : '',
        credit: l.credit > 0 ? String(l.credit) : ''
      })
    );
    setLines(loaded.length > 0 ? loaded : [newLine(), newLine()]);
  }, [journal, loadedId]);

  if (isEdit && journalQuery.isLoading) {
    return <LoadingState label="Loading journal entry..." />;
  }
  if (isEdit && (journalQuery.isError || !journal)) {
    return (
      <ErrorState
        message={journalQuery.error ? getErrorMessage(journalQuery.error) : 'Journal entry not found.'}
        onRetry={() => journalQuery.refetch()}
      />
    );
  }
  if (journal && journal.status !== 'Draft') {
    return (
      <div className="card" style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
        <div className="alert-error">
          Journal {journal.journalNumber} is {journal.status} and can no longer be edited.
        </div>
        <div>
          <Link to={`/accounting/journals/${journal.id}`} className="btn">Back to journal</Link>
        </div>
      </div>
    );
  }

  const currencyCode = journal?.currencyCode ?? settingsQuery.data?.baseCurrencyCode ?? null;
  const accounts = accountsQuery.data ?? [];
  const totals = computeJournalTotals(lines);
  const hasAmounts = totals.totalDebit !== 0 || totals.totalCredit !== 0;
  const postableIssues = validatePostable(lines);
  const isSaving = createMutation.isPending || updateMutation.isPending;

  const updateLine = (key: string, patch: Partial<JournalLineDraft>) =>
    setLines((prev) => prev.map((l) => (l.key === key ? { ...l, ...patch } : l)));

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    const validation = validateJournalForm(entryDate, description, lines);
    setErrors(validation);
    if (validation.length > 0) return;

    const req = buildJournalRequest(entryDate, description, referenceNumber, lines);
    try {
      const saved = isEdit
        ? await updateMutation.mutateAsync(req)
        : await createMutation.mutateAsync(req);
      navigate(`/accounting/journals/${saved.id}`);
    } catch (err) {
      setErrors([getErrorMessage(err)]);
    }
  };

  const th: React.CSSProperties = { padding: '10px 12px', textAlign: 'left' };

  return (
    <form onSubmit={handleSubmit} style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader
        title={isEdit ? `Edit Journal ${journal?.journalNumber ?? ''}` : 'New Journal Entry'}
        subtitle="Drafts may be saved unbalanced, but must balance before they can be submitted."
        actions={
          <Link to={isEdit ? `/accounting/journals/${id}` : '/accounting/journals'} className="btn">
            Cancel
          </Link>
        }
      />

      {errors.length > 0 && (
        <div className="alert-error">
          <ul style={{ margin: 0, paddingLeft: 18 }}>
            {errors.map((msg, i) => (
              <li key={i}>{msg}</li>
            ))}
          </ul>
        </div>
      )}

      <div className="card" style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', gap: 12 }}>
        <div>
          <label style={labelStyle} htmlFor="je-date">Entry Date *</label>
          <input id="je-date" type="date" style={inputStyle} value={entryDate} onChange={(e) => setEntryDate(e.target.value)} />
        </div>
        <div>
          <label style={labelStyle} htmlFor="je-ref">Reference</label>
          <input id="je-ref" style={inputStyle} value={referenceNumber} onChange={(e) => setReferenceNumber(e.target.value)} />
        </div>
        <div>
          <label style={labelStyle} htmlFor="je-currency">Currency</label>
          <input id="je-currency" style={inputStyle} value={currencyCode ?? 'Company base currency'} readOnly disabled />
        </div>
        <div style={{ gridColumn: '1 / -1' }}>
          <label style={labelStyle} htmlFor="je-desc">Description *</label>
          <input id="je-desc" style={inputStyle} value={description} onChange={(e) => setDescription(e.target.value)} />
        </div>
      </div>

      <div className="card" style={{ padding: 0, overflowX: 'auto' }}>
        <div style={{ padding: '12px 14px', fontWeight: 600, borderBottom: '1px solid var(--color-border)' }}>
          Journal Lines
        </div>
        {accountsQuery.isError && (
          <div className="alert-error" style={{ margin: 12 }}>
            Failed to load accounts: {getErrorMessage(accountsQuery.error)}
          </div>
        )}
        <table style={{ width: '100%', borderCollapse: 'collapse' }}>
          <thead>
            <tr style={{ borderBottom: '1px solid var(--color-border)' }}>
              <th style={th}>#</th>
              <th style={{ ...th, minWidth: 240 }}>Account</th>
              <th style={{ ...th, minWidth: 180 }}>Description</th>
              <th style={{ ...th, width: 140 }}>Debit</th>
              <th style={{ ...th, width: 140 }}>Credit</th>
              <th style={th} />
            </tr>
          </thead>
          <tbody>
            {lines.map((line, index) => (
              <tr key={line.key} style={{ borderBottom: '1px solid var(--color-border)' }}>
                <td style={{ padding: '8px 12px' }}>{index + 1}</td>
                <td style={{ padding: '8px 12px' }}>
                  <select
                    aria-label={`Account for line ${index + 1}`}
                    style={inputStyle}
                    value={line.accountId}
                    onChange={(e) => updateLine(line.key, { accountId: e.target.value })}
                  >
                    <option value="">{accountsQuery.isLoading ? 'Loading accounts...' : 'Select account...'}</option>
                    {accounts.map((a) => (
                      <option key={a.id} value={a.id}>
                        {a.code} — {a.name}
                      </option>
                    ))}
                  </select>
                </td>
                <td style={{ padding: '8px 12px' }}>
                  <input
                    aria-label={`Description for line ${index + 1}`}
                    style={inputStyle}
                    value={line.description}
                    onChange={(e) => updateLine(line.key, { description: e.target.value })}
                  />
                </td>
                <td style={{ padding: '8px 12px' }}>
                  <input
                    aria-label={`Debit for line ${index + 1}`}
                    type="number"
                    min="0"
                    step="0.01"
                    style={{ ...inputStyle, textAlign: 'right' }}
                    value={line.debit}
                    onChange={(e) =>
                      updateLine(line.key, { debit: e.target.value, credit: e.target.value ? '' : line.credit })
                    }
                  />
                </td>
                <td style={{ padding: '8px 12px' }}>
                  <input
                    aria-label={`Credit for line ${index + 1}`}
                    type="number"
                    min="0"
                    step="0.01"
                    style={{ ...inputStyle, textAlign: 'right' }}
                    value={line.credit}
                    onChange={(e) =>
                      updateLine(line.key, { credit: e.target.value, debit: e.target.value ? '' : line.debit })
                    }
                  />
                </td>
                <td style={{ padding: '8px 12px' }}>
                  <button
                    type="button"
                    className="btn"
                    aria-label={`Remove line ${index + 1}`}
                    disabled={lines.length <= 1}
                    onClick={() => setLines((prev) => prev.filter((l) => l.key !== line.key))}
                  >
                    Remove
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
          <tfoot>
            <tr style={{ fontWeight: 600 }}>
              <td style={{ padding: '10px 12px' }} colSpan={3}>
                <button type="button" className="btn" onClick={() => setLines((prev) => [...prev, newLine()])}>
                  + Add Line
                </button>
              </td>
              <td style={{ padding: '10px 12px', textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                {formatCurrency(totals.totalDebit, currencyCode)}
              </td>
              <td style={{ padding: '10px 12px', textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                {formatCurrency(totals.totalCredit, currencyCode)}
              </td>
              <td />
            </tr>
          </tfoot>
        </table>
      </div>

      <div className="card" style={{ display: 'flex', gap: 16, alignItems: 'center', flexWrap: 'wrap', justifyContent: 'space-between' }}>
        <div style={{ display: 'flex', gap: 12, alignItems: 'center', flexWrap: 'wrap' }}>
          <span
            className="badge"
            role="status"
            style={{
              background: hasAmounts && totals.isBalanced ? 'var(--color-success-soft)' : 'var(--color-danger-soft)',
              color: hasAmounts && totals.isBalanced ? 'var(--color-success)' : 'var(--color-danger)'
            }}
          >
            {hasAmounts && totals.isBalanced ? 'Balanced' : 'Out of balance'}
          </span>
          <span style={{ fontVariantNumeric: 'tabular-nums' }}>
            Difference: <strong>{formatCurrency(Math.abs(totals.difference), currencyCode)}</strong>
          </span>
          {lines.some((l) => !isBlankLine(l)) && postableIssues.length > 0 && (
            <span style={{ color: 'var(--color-text-muted)', fontSize: 13 }}>
              Cannot be submitted yet: {postableIssues.join(' ')}
            </span>
          )}
        </div>
        <button type="submit" className="btn btn-primary" disabled={isSaving}>
          {isSaving ? 'Saving...' : 'Save Draft'}
        </button>
      </div>
    </form>
  );
}
