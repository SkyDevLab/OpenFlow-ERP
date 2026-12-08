import { formatCurrency } from '../../features/inventory/inventoryFormatters';

export interface DocumentTotalsCardProps {
  subtotal: number;
  taxTotal: number;
  grandTotal: number;
  currencyCode?: string | null;
}

export function DocumentTotalsCard({
  subtotal,
  taxTotal,
  grandTotal,
  currencyCode
}: DocumentTotalsCardProps) {
  return (
    <div
      className="card"
      style={{
        display: 'flex',
        flexDirection: 'column',
        gap: 10,
        minWidth: 260
      }}
    >
      <div style={{ display: 'flex', justifyContent: 'space-between', gap: 16 }}>
        <span style={{ color: 'var(--color-text-muted)' }}>Subtotal</span>
        <span style={{ fontVariantNumeric: 'tabular-nums' }}>
          {formatCurrency(subtotal, currencyCode)}
        </span>
      </div>
      <div style={{ display: 'flex', justifyContent: 'space-between', gap: 16 }}>
        <span style={{ color: 'var(--color-text-muted)' }}>Tax Total</span>
        <span style={{ fontVariantNumeric: 'tabular-nums' }}>
          {formatCurrency(taxTotal, currencyCode)}
        </span>
      </div>
      <div
        style={{
          display: 'flex',
          justifyContent: 'space-between',
          gap: 16,
          paddingTop: 10,
          borderTop: '1px solid var(--color-border)',
          fontWeight: 700,
          fontSize: 16
        }}
      >
        <span>Grand Total</span>
        <span style={{ fontVariantNumeric: 'tabular-nums' }}>
          {formatCurrency(grandTotal, currencyCode)}
        </span>
      </div>
    </div>
  );
}
