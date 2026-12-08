import { StockMovementType } from '../../api/inventoryTypes';

export function formatQuantity(value: number | null | undefined, precision = 2): string {
  if (value === null || value === undefined || Number.isNaN(value)) {
    return '0';
  }
  const safePrecision = Math.max(0, Math.min(6, precision));
  return value.toLocaleString(undefined, {
    minimumFractionDigits: 0,
    maximumFractionDigits: safePrecision
  });
}

export function formatCurrency(value: number | null | undefined, currencyCode?: string | null): string {
  if (value === null || value === undefined || Number.isNaN(value)) {
    return '-';
  }
  const code = currencyCode?.trim();
  if (code) {
    try {
      return new Intl.NumberFormat(undefined, {
        style: 'currency',
        currency: code,
        minimumFractionDigits: 2,
        maximumFractionDigits: 4
      }).format(value);
    } catch {
      return `${code} ${value.toFixed(2)}`;
    }
  }
  return value.toLocaleString(undefined, {
    minimumFractionDigits: 2,
    maximumFractionDigits: 4
  });
}

export function formatUnitCost(value: number | null | undefined, currencyCode?: string | null): string {
  if (value === null || value === undefined || Number.isNaN(value)) {
    return '-';
  }
  const formatted = value.toLocaleString(undefined, {
    minimumFractionDigits: 2,
    maximumFractionDigits: 6
  });
  return currencyCode?.trim() ? `${currencyCode.trim()} ${formatted}` : formatted;
}

export function formatMovementType(type: StockMovementType): string {
  switch (type) {
    case StockMovementType.OpeningBalance:
      return 'Opening Balance';
    case StockMovementType.Receipt:
      return 'Receipt';
    case StockMovementType.Issue:
      return 'Issue';
    case StockMovementType.AdjustmentIn:
      return 'Adjustment (+)';
    case StockMovementType.AdjustmentOut:
      return 'Adjustment (-)';
    case StockMovementType.TransferOut:
      return 'Transfer Out';
    case StockMovementType.TransferIn:
      return 'Transfer In';
    default:
      return `Movement (${type})`;
  }
}

export function formatDateTime(iso: string | null | undefined): string {
  if (!iso) {
    return '-';
  }
  const date = new Date(iso);
  return Number.isNaN(date.getTime()) ? iso : date.toLocaleString();
}
