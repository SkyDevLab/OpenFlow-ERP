import { useState, type CSSProperties } from 'react';
import { Link } from 'react-router-dom';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import {
  useDetailedReconciliationQuery,
  useMovementProductsQuery
} from '../hooks/useMovementsAndReconciliation';
import { formatCurrency, formatQuantity } from '../inventoryFormatters';

const kpiGridStyle: CSSProperties = {
  display: 'grid',
  gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))',
  gap: 16,
  marginBottom: 16
};

const kpiLabelStyle: CSSProperties = {
  fontSize: 12,
  fontWeight: 600,
  textTransform: 'uppercase',
  letterSpacing: '0.04em',
  color: 'var(--color-text-muted)',
  marginBottom: 6
};

const kpiValueStyle: CSSProperties = {
  fontSize: 24,
  fontWeight: 700,
  lineHeight: 1.2
};

const inputStyle: CSSProperties = {
  padding: '8px 12px',
  borderRadius: 'var(--radius-sm)',
  border: '1px solid var(--color-border)',
  background: 'var(--color-surface)',
  color: 'var(--color-text)',
  minHeight: 36
};

const tableCellStyle: CSSProperties = {
  padding: '10px 12px',
  borderBottom: '1px solid var(--color-border)',
  verticalAlign: 'middle'
};

const tableHeaderStyle: CSSProperties = {
  ...tableCellStyle,
  fontSize: 12,
  fontWeight: 600,
  textTransform: 'uppercase',
  letterSpacing: '0.03em',
  color: 'var(--color-text-muted)',
  textAlign: 'left'
};

export function ReconciliationPage() {
  const [productId, setProductId] = useState('');

  const productsQuery = useMovementProductsQuery();
  const reconciliationQuery = useDetailedReconciliationQuery(productId || undefined);

  const items = reconciliationQuery.data ?? [];
  const totalChecked = items.length;
  const consistentCount = items.filter((item) => item.isConsistent).length;
  const discrepancyCount = totalChecked - consistentCount;

  return (
    <div>
      <PageHeader
        title="Stock Reconciliation"
        subtitle="Verify persisted stock balances against the movement ledger and valuation accounts."
        actions={
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => void reconciliationQuery.refetch()}
            disabled={reconciliationQuery.isFetching}
          >
            {reconciliationQuery.isFetching ? 'Refreshing...' : 'Refresh'}
          </button>
        }
      />

      <div className="card" style={{ marginBottom: 16 }}>
        <div
          style={{
            display: 'flex',
            gap: 12,
            flexWrap: 'wrap',
            alignItems: 'center',
            justifyContent: 'space-between'
          }}
        >
          <div style={{ display: 'flex', gap: 12, alignItems: 'center', flexWrap: 'wrap' }}>
            <label
              htmlFor="reconciliation-product-filter"
              style={{ fontSize: 13, fontWeight: 600, color: 'var(--color-text-muted)' }}
            >
              Product
            </label>
            <select
              id="reconciliation-product-filter"
              value={productId}
              onChange={(e) => setProductId(e.target.value)}
              style={{ ...inputStyle, minWidth: 260 }}
            >
              <option value="">All Products</option>
              {productsQuery.data?.items.map((product) => (
                <option key={product.id} value={product.id}>
                  {product.sku} - {product.name}
                </option>
              ))}
            </select>
            {productId && (
              <button
                type="button"
                className="btn"
                onClick={() => setProductId('')}
              >
                Clear
              </button>
            )}
          </div>
        </div>
      </div>

      {reconciliationQuery.isLoading && (
        <LoadingState label="Running stock reconciliation check..." />
      )}

      {reconciliationQuery.isError && (
        <ErrorState
          title="Unable to load reconciliation report"
          message={
            reconciliationQuery.error instanceof Error
              ? reconciliationQuery.error.message
              : 'An unexpected error occurred.'
          }
          onRetry={() => void reconciliationQuery.refetch()}
        />
      )}

      {reconciliationQuery.data && (
        <>
          <div style={kpiGridStyle}>
            <div className="card">
              <div style={kpiLabelStyle}>Total Accounts Checked</div>
              <div style={kpiValueStyle}>{totalChecked}</div>
            </div>

            <div className="card">
              <div style={kpiLabelStyle}>Consistent</div>
              <div style={kpiValueStyle}>{consistentCount}</div>
            </div>

            <div className="card">
              <div style={kpiLabelStyle}>Discrepancies</div>
              <div
                style={{
                  ...kpiValueStyle,
                  color: discrepancyCount > 0 ? 'var(--color-danger)' : 'var(--color-text)'
                }}
              >
                {discrepancyCount}
              </div>
            </div>
          </div>

          <div className="card">
            {items.length === 0 ? (
              <div
                style={{
                  padding: '28px 12px',
                  textAlign: 'center',
                  color: 'var(--color-text-muted)'
                }}
              >
                No stock, movement, or valuation accounts found for reconciliation.
              </div>
            ) : (
              <div style={{ overflowX: 'auto' }}>
                <table style={{ width: '100%', borderCollapse: 'collapse' }}>
                  <thead>
                    <tr>
                      <th style={tableHeaderStyle}>Product</th>
                      <th style={tableHeaderStyle}>Warehouse / Location</th>
                      <th style={{ ...tableHeaderStyle, textAlign: 'right' }}>
                        Persisted Balance
                      </th>
                      <th style={{ ...tableHeaderStyle, textAlign: 'right' }}>Ledger Balance</th>
                      <th style={{ ...tableHeaderStyle, textAlign: 'right' }}>
                        Valuation Qty &amp; Value
                      </th>
                      <th style={tableHeaderStyle}>Status</th>
                    </tr>
                  </thead>
                  <tbody>
                    {items.map((item) => (
                      <tr
                        key={`${item.productId}-${item.warehouseId}-${item.storageLocationId ?? 'none'}`}
                      >
                        <td style={tableCellStyle}>
                          <Link
                            to={`/inventory/products/${item.productId}`}
                            style={{ fontWeight: 600 }}
                          >
                            {item.productSku || item.productId}
                          </Link>
                          {item.productName && (
                            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                              {item.productName}
                            </div>
                          )}
                        </td>
                        <td style={tableCellStyle}>
                          <span>{item.warehouseCode || item.warehouseId}</span>
                          {item.storageLocationCode && (
                            <span style={{ color: 'var(--color-text-muted)' }}>
                              {' '}
                              / {item.storageLocationCode}
                            </span>
                          )}
                        </td>
                        <td style={{ ...tableCellStyle, textAlign: 'right' }}>
                          {formatQuantity(item.persistedBalance)}
                        </td>
                        <td style={{ ...tableCellStyle, textAlign: 'right' }}>
                          {formatQuantity(item.ledgerBalance)}
                        </td>
                        <td style={{ ...tableCellStyle, textAlign: 'right' }}>
                          <div>{formatQuantity(item.valuationQuantity)}</div>
                          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                            {formatCurrency(item.valuationTotalValue, item.currencyCode)}
                          </div>
                        </td>
                        <td style={tableCellStyle}>
                          {item.isConsistent ? (
                            <span
                              className="badge"
                              style={{
                                background: '#dcfce7',
                                color: '#166534'
                              }}
                            >
                              Consistent
                            </span>
                          ) : (
                            <span
                              className="badge"
                              style={{
                                background: 'var(--color-danger-soft)',
                                color: 'var(--color-danger)'
                              }}
                            >
                              Discrepancy
                            </span>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </div>
        </>
      )}
    </div>
  );
}
