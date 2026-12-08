import React from 'react';
import {
  EditableDocumentLine,
  computeDocumentLineTotals
} from '../../api/businessDocumentTypes';
import { CatalogProductDto } from '../../api/catalogTypes';
import { formatCurrency } from '../../features/inventory/inventoryFormatters';

export interface DocumentLineEditorProps {
  lines: EditableDocumentLine[];
  products: CatalogProductDto[];
  priceLabel?: string;
  readOnly?: boolean;
  onChange: (lines: EditableDocumentLine[]) => void;
}

function createLineKey(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  return `line-${Date.now()}-${Math.random().toString(36).slice(2, 9)}`;
}

const inputStyle: React.CSSProperties = {
  width: '100%',
  padding: '6px 8px',
  borderRadius: 'var(--radius-sm)',
  border: '1px solid var(--color-border)',
  background: 'var(--color-surface)',
  color: 'var(--color-text)'
};

const thStyle: React.CSSProperties = {
  textAlign: 'left',
  padding: '8px 10px',
  borderBottom: '1px solid var(--color-border)',
  color: 'var(--color-text-muted)',
  fontWeight: 600,
  fontSize: 12,
  textTransform: 'uppercase',
  letterSpacing: '0.03em'
};

const tdStyle: React.CSSProperties = {
  padding: '8px 10px',
  borderBottom: '1px solid var(--color-border)',
  verticalAlign: 'middle'
};

export function DocumentLineEditor({
  lines,
  products,
  priceLabel = 'Unit Price',
  readOnly = false,
  onChange
}: DocumentLineEditorProps) {
  const productMap = new Map<string, CatalogProductDto>();
  for (const product of products) {
    productMap.set(product.id, product);
  }

  const updateLine = (key: string, patch: Partial<EditableDocumentLine>) => {
    onChange(
      lines.map((line) => (line.key === key ? { ...line, ...patch } : line))
    );
  };

  const removeLine = (key: string) => {
    onChange(lines.filter((line) => line.key !== key));
  };

  const addLine = () => {
    onChange([
      ...lines,
      {
        key: createLineKey(),
        productId: '',
        quantity: '1',
        unitPrice: '0',
        taxRatePercent: '0',
        notes: ''
      }
    ]);
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
      <div style={{ overflowX: 'auto' }}>
        <table style={{ width: '100%', borderCollapse: 'collapse' }}>
          <thead>
            <tr>
              <th style={{ ...thStyle, minWidth: 240 }}>Product</th>
              <th style={{ ...thStyle, width: 110, textAlign: 'right' }}>Quantity</th>
              <th style={{ ...thStyle, width: 130, textAlign: 'right' }}>{priceLabel}</th>
              <th style={{ ...thStyle, width: 100, textAlign: 'right' }}>Tax %</th>
              <th style={{ ...thStyle, width: 130, textAlign: 'right' }}>Line Total</th>
              {!readOnly && <th style={{ ...thStyle, width: 90, textAlign: 'right' }}>Actions</th>}
            </tr>
          </thead>
          <tbody>
            {lines.length === 0 ? (
              <tr>
                <td
                  colSpan={readOnly ? 5 : 6}
                  style={{
                    ...tdStyle,
                    textAlign: 'center',
                    color: 'var(--color-text-muted)',
                    padding: '20px 10px'
                  }}
                >
                  No document lines.
                </td>
              </tr>
            ) : (
              lines.map((line) => {
                const qty = Number.parseFloat(line.quantity);
                const price = Number.parseFloat(line.unitPrice);
                const tax = Number.parseFloat(line.taxRatePercent);
                const { lineTotal } = computeDocumentLineTotals(
                  Number.isFinite(qty) ? qty : 0,
                  Number.isFinite(price) ? price : 0,
                  Number.isFinite(tax) ? tax : 0
                );
                const selectedProduct = productMap.get(line.productId);

                return (
                  <tr key={line.key}>
                    <td style={tdStyle}>
                      {readOnly ? (
                        <span>
                          {selectedProduct
                            ? `${selectedProduct.sku} — ${selectedProduct.name}`
                            : line.productId || '-'}
                        </span>
                      ) : (
                        <select
                          aria-label="Product"
                          value={line.productId}
                          onChange={(e) => updateLine(line.key, { productId: e.target.value })}
                          style={inputStyle}
                        >
                          <option value="">Select a product...</option>
                          {products.map((product) => (
                            <option key={product.id} value={product.id}>
                              {product.sku} — {product.name}
                            </option>
                          ))}
                        </select>
                      )}
                    </td>
                    <td style={{ ...tdStyle, textAlign: 'right' }}>
                      {readOnly ? (
                        <span style={{ fontVariantNumeric: 'tabular-nums' }}>{line.quantity}</span>
                      ) : (
                        <input
                          type="number"
                          aria-label="Quantity"
                          min="0"
                          step="any"
                          value={line.quantity}
                          onChange={(e) => updateLine(line.key, { quantity: e.target.value })}
                          style={{ ...inputStyle, textAlign: 'right' }}
                        />
                      )}
                    </td>
                    <td style={{ ...tdStyle, textAlign: 'right' }}>
                      {readOnly ? (
                        <span style={{ fontVariantNumeric: 'tabular-nums' }}>
                          {formatCurrency(Number.isFinite(price) ? price : 0)}
                        </span>
                      ) : (
                        <input
                          type="number"
                          aria-label={priceLabel}
                          min="0"
                          step="any"
                          value={line.unitPrice}
                          onChange={(e) => updateLine(line.key, { unitPrice: e.target.value })}
                          style={{ ...inputStyle, textAlign: 'right' }}
                        />
                      )}
                    </td>
                    <td style={{ ...tdStyle, textAlign: 'right' }}>
                      {readOnly ? (
                        <span style={{ fontVariantNumeric: 'tabular-nums' }}>{line.taxRatePercent}%</span>
                      ) : (
                        <input
                          type="number"
                          aria-label="Tax %"
                          min="0"
                          step="any"
                          value={line.taxRatePercent}
                          onChange={(e) => updateLine(line.key, { taxRatePercent: e.target.value })}
                          style={{ ...inputStyle, textAlign: 'right' }}
                        />
                      )}
                    </td>
                    <td
                      style={{
                        ...tdStyle,
                        textAlign: 'right',
                        fontWeight: 600,
                        fontVariantNumeric: 'tabular-nums'
                      }}
                    >
                      {formatCurrency(lineTotal)}
                    </td>
                    {!readOnly && (
                      <td style={{ ...tdStyle, textAlign: 'right' }}>
                        <button
                          type="button"
                          className="btn"
                          onClick={() => removeLine(line.key)}
                          style={{ padding: '4px 10px', fontSize: 12 }}
                        >
                          Remove
                        </button>
                      </td>
                    )}
                  </tr>
                );
              })
            )}
          </tbody>
        </table>
      </div>

      {!readOnly && (
        <div>
          <button type="button" className="btn" onClick={addLine}>
            + Add Line
          </button>
        </div>
      )}
    </div>
  );
}
