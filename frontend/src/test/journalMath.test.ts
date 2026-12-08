import { describe, expect, it } from 'vitest';
import {
  buildJournalRequest,
  computeJournalTotals,
  JournalLineDraft,
  validateJournalForm,
  validateJournalLines,
  validatePostable
} from '../features/accounting/journalMath';

function line(partial: Partial<JournalLineDraft>): JournalLineDraft {
  return { key: 'k', accountId: '', description: '', debit: '', credit: '', ...partial };
}

describe('journal math', () => {
  it('sums totals without floating point drift and detects balance', () => {
    const totals = computeJournalTotals([
      { debit: '0.1', credit: '' },
      { debit: '0.2', credit: '' },
      { debit: '', credit: '0.3' }
    ]);
    expect(totals.totalDebit).toBe(0.3);
    expect(totals.isBalanced).toBe(true);
    expect(totals.difference).toBe(0);
  });

  it('reports the difference when out of balance', () => {
    const totals = computeJournalTotals([
      { debit: '100', credit: '' },
      { debit: '', credit: '40.5' }
    ]);
    expect(totals.isBalanced).toBe(false);
    expect(totals.difference).toBe(59.5);
  });

  it('rejects lines with both debit and credit, neither, or no account', () => {
    const errors = validateJournalLines([
      line({ accountId: 'a', debit: '5', credit: '5' }),
      line({ accountId: 'a' , description: 'x' }),
      line({ debit: '5' })
    ]);
    expect(errors).toHaveLength(3);
    expect(errors[0]).toMatch(/not both/);
    expect(errors[1]).toMatch(/greater than zero/);
    expect(errors[2]).toMatch(/select an account/);
  });

  it('ignores blank lines and requires two balanced lines to submit', () => {
    const one = [line({ accountId: 'a', debit: '10' }), line({})];
    expect(validateJournalLines(one)).toEqual([]);
    expect(validatePostable(one)).toHaveLength(2);

    const balanced = [line({ accountId: 'a', debit: '10' }), line({ accountId: 'b', credit: '10' })];
    expect(validatePostable(balanced)).toEqual([]);
  });

  it('requires date, description and at least one line; builds a trimmed request', () => {
    expect(validateJournalForm('', ' ', [line({})])).toHaveLength(3);
    const req = buildJournalRequest('2026-01-31', ' Accrual ', ' ', [
      line({ accountId: 'a', debit: '10', description: ' memo ' }),
      line({ accountId: 'b', credit: '10' }),
      line({})
    ]);
    expect(req).toEqual({
      entryDate: '2026-01-31',
      description: 'Accrual',
      referenceNumber: null,
      lines: [
        { accountId: 'a', description: 'memo', debit: 10, credit: 0 },
        { accountId: 'b', description: null, debit: 0, credit: 10 }
      ]
    });
  });
});
