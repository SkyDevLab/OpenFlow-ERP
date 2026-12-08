import { JournalEntryRequest } from '../../api/accountingApi';

export interface JournalLineDraft {
  key: string;
  accountId: string;
  description: string;
  debit: string;
  credit: string;
}

export interface JournalTotals {
  totalDebit: number;
  totalCredit: number;
  difference: number;
  isBalanced: boolean;
}

const SCALE = 10000;

function toUnits(value: string | number): number {
  const parsed = typeof value === 'number' ? value : Number.parseFloat(value);
  return Number.isFinite(parsed) ? Math.round(parsed * SCALE) : 0;
}

export function parseAmount(value: string): number {
  const trimmed = value.trim();
  if (trimmed === '') return 0;
  const parsed = Number(trimmed);
  return Number.isFinite(parsed) ? parsed : Number.NaN;
}

export function computeJournalTotals(lines: Pick<JournalLineDraft, 'debit' | 'credit'>[]): JournalTotals {
  let debit = 0;
  let credit = 0;
  for (const line of lines) {
    debit += toUnits(line.debit);
    credit += toUnits(line.credit);
  }
  return {
    totalDebit: debit / SCALE,
    totalCredit: credit / SCALE,
    difference: (debit - credit) / SCALE,
    isBalanced: debit === credit
  };
}

export function isBlankLine(line: JournalLineDraft): boolean {
  return !line.accountId && !line.description.trim() && !line.debit.trim() && !line.credit.trim();
}

export function validateJournalLines(lines: JournalLineDraft[]): string[] {
  const errors: string[] = [];
  const used = lines.filter((l) => !isBlankLine(l));

  used.forEach((line, index) => {
    const n = index + 1;
    const debit = parseAmount(line.debit);
    const credit = parseAmount(line.credit);
    if (!line.accountId) {
      errors.push(`Line ${n}: select an account.`);
    }
    if (Number.isNaN(debit) || Number.isNaN(credit) || debit < 0 || credit < 0) {
      errors.push(`Line ${n}: amounts must be valid non-negative numbers.`);
    } else if (debit > 0 && credit > 0) {
      errors.push(`Line ${n}: enter either a debit or a credit, not both.`);
    } else if (debit === 0 && credit === 0) {
      errors.push(`Line ${n}: enter a debit or credit amount greater than zero.`);
    }
  });

  return errors;
}

/** Extra rules that must hold before a journal can be submitted/posted. */
export function validatePostable(lines: JournalLineDraft[]): string[] {
  const used = lines.filter((l) => !isBlankLine(l));
  const errors: string[] = [];
  if (used.length < 2) {
    errors.push('A journal needs at least two lines to be submitted.');
  }
  if (!computeJournalTotals(used).isBalanced) {
    errors.push('Total debits must equal total credits to be submitted.');
  }
  return errors;
}

export function validateJournalForm(
  entryDate: string,
  description: string,
  lines: JournalLineDraft[]
): string[] {
  const errors: string[] = [];
  if (!entryDate) errors.push('Entry date is required.');
  if (!description.trim()) errors.push('Description is required.');
  if (lines.filter((l) => !isBlankLine(l)).length === 0) {
    errors.push('Add at least one journal line.');
  }
  errors.push(...validateJournalLines(lines));
  return errors;
}

export function buildJournalRequest(
  entryDate: string,
  description: string,
  referenceNumber: string,
  lines: JournalLineDraft[]
): JournalEntryRequest {
  return {
    entryDate,
    description: description.trim(),
    referenceNumber: referenceNumber.trim() || null,
    lines: lines
      .filter((l) => !isBlankLine(l))
      .map((l) => ({
        accountId: l.accountId,
        description: l.description.trim() || null,
        debit: parseAmount(l.debit),
        credit: parseAmount(l.credit)
      }))
  };
}
