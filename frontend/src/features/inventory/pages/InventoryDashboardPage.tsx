import type { CSSProperties } from 'react';
import { Link } from 'react-router-dom';
import { PermissionGate } from '../../../auth/PermissionGate';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import { useInventoryDashboardQuery } from '../hooks/useInventoryDashboard';
import {
  formatCurrency,
  formatDateTime,
  formatMovementType,
  formatQuantity,
  formatUnitCost
} from '../inventoryFormatters';

const kpiGridStyle: CSSProperties = {
  display: 'grid',
  gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))',
  gap: 16,
  marginBottom: 20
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

export function InventoryDashboardPage() {
  const { data, isLoading, isError, error, refetch, isFetching } = useInventoryDashboardQuery();

  return (
    <div>
      <PageHeader
        title="Inventory Dashboard"
        subtitle="Real-time overview of stock quantities, valuation, warehouses, and recent movements."
        actions={
          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
            <PermissionGate permission="inventory.stock.read">
              <Link to="/inventory/stock" className="btn">
                Stock Overview
              </Link>
            </PermissionGate>
            <PermissionGate
              anyOf={[
                'inventory.stock.open',
                'inventory.stock.receive',
                'inventory.stock.issue',
                'inventory.stock.adjust'
              ]}
            >
              <Link to="/inventory/operations" className="btn btn-primary">
                Stock Operations
              </Link>
            </PermissionGate>
            <PermissionGate anyOf={['inventory.stock.transfer', 'inventory.stock.reverse']}>
              <Link to="/inventory/transfers" className="btn">
                Transfers
              </Link>
            </PermissionGate>
            <PermissionGate permission="inventory.warehouses.read">
              <Link to="/inventory/warehouses" className="btn">
                Warehouses
              </Link>
            </PermissionGate>
          </div>
        }
      />

      {isLoading && <LoadingState label="Loading inventory dashboard..." />}

      {isError && (
        <ErrorState
          title="Unable to load inventory dashboard"
          message={error instanceof Error ? error.message : 'An unexpected error occurred.'}
          onRetry={() => void refetch()}
        />
      )}

      {data && (
        <>
          <div style={kpiGridStyle}>
            <div className="card">
              <div style={kpiLabelStyle}>Total Quantity on Hand</div>
              <div style={kpiValueStyle}>{formatQuantity(data.totalQuantityOnHand)}</div>
              <div style={{ marginTop: 6, fontSize: 12, color: 'var(--color-text-muted)' }}>
                Aggregate units across all locations
              </div>
            </div>

            <div className="card">
              <div style={kpiLabelStyle}>Total Inventory Value</div>
              <div style={kpiValueStyle}>
                {formatCurrency(data.totalInventoryValue, data.currencyCode)}
              </div>
              <div style={{ marginTop: 6, fontSize: 12, color: 'var(--color-text-muted)' }}>
                Currency: {data.currencyCode ?? 'Default'}
              </div>
            </div>

            <div className="card">
              <div style={kpiLabelStyle}>Active Warehouses</div>
              <div style={kpiValueStyle}>
                {data.activeWarehouseCount} / {data.totalWarehouseCount}
              </div>
              <div style={{ marginTop: 6, fontSize: 12, color: 'var(--color-text-muted)' }}>
                Active out of total configured warehouses
              </div>
            </div>

            <div className="card">
              <div style={kpiLabelStyle}>Stocked Products &amp; Zero-Stock</div>
              <div style={kpiValueStyle}>{data.stockedProductCount}</div>
              <div style={{ marginTop: 6, fontSize: 12, color: 'var(--color-text-muted)' }}>
                {data.zeroStockAccountCount} zero-stock{' '}
                {data.zeroStockAccountCount === 1 ? 'balance' : 'balances'}
              </div>
            </div>
          </div>

          <div className="card">
            <div
              style={{
                display: 'flex',
                justifyContent: 'space-between',
                alignItems: 'center',
                gap: 12,
                marginBottom: 14,
                flexWrap: 'wrap'
              }}
            >
              <div>
                <h2 style={{ margin: 0, fontSize: 16, fontWeight: 600 }}>Recent Stock Movements</h2>
                <p style={{ margin: '2px 0 0', fontSize: 13, color: 'var(--color-text-muted)' }}>
                  Latest recorded receipts, issues, adjustments, and transfers
                </p>
              </div>
              {isFetching && (
                <span className="badge" aria-live="polite">
                  Refreshing...
                </span>
              )}
            </div>

            {data.recentMovements.length === 0 ? (
              <div
                style={{
                  padding: '24px 12px',
                  textAlign: 'center',
                  color: 'var(--color-text-muted)'
                }}
              >
                No stock movements have been recorded yet.
              </div>
            ) : (
              <div style={{ overflowX: 'auto' }}>
                <table style={{ width: '100%', borderCollapse: 'collapse', minWidth: 760 }}>
                  <thead>
                    <tr>
                      <th style={tableHeaderStyle}>Product</th>
                      <th style={tableHeaderStyle}>Movement Type</th>
                      <th style={tableHeaderStyle}>Warehouse</th>
                      <th style={{ ...tableHeaderStyle, textAlign: 'right' }}>Quantity</th>
                      <th style={{ ...tableHeaderStyle, textAlign: 'right' }}>Unit Cost</th>
                      <th style={{ ...tableHeaderStyle, textAlign: 'right' }}>Value Change</th>
                      <th style={tableHeaderStyle}>Reference</th>
                      <th style={tableHeaderStyle}>Timestamp</th>
                    </tr>
                  </thead>
                  <tbody>
                    {data.recentMovements.map((movement) => (
                      <tr key={movement.id}>
                        <td style={tableCellStyle}>
                          <Link
                            to={`/inventory/products/${movement.productId}`}
                            style={{ fontWeight: 600 }}
                          >
                            {movement.productSku}
                          </Link>
                          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                            {movement.productName}
                          </div>
                        </td>
                        <td style={tableCellStyle}>
                          <span className="badge">{formatMovementType(movement.movementType)}</span>
                        </td>
                        <td style={tableCellStyle}>
                          <span>{movement.warehouseCode}</span>
                          {movement.storageLocationCode && (
                            <span style={{ color: 'var(--color-text-muted)' }}>
                              {' '}
                              / {movement.storageLocationCode}
                            </span>
                          )}
                        </td>
                        <td style={{ ...tableCellStyle, textAlign: 'right', fontWeight: 500 }}>
                          {formatQuantity(movement.quantity)}
                        </td>
                        <td style={{ ...tableCellStyle, textAlign: 'right' }}>
                          {formatUnitCost(movement.unitCost, movement.currencyCode)}
                        </td>
                        <td style={{ ...tableCellStyle, textAlign: 'right', fontWeight: 500 }}>
                          {formatCurrency(movement.totalValueChange, movement.currencyCode)}
                        </td>
                        <td style={tableCellStyle}>{movement.referenceNumber ?? '-'}</td>
                        <td style={{ ...tableCellStyle, whiteSpace: 'nowrap' }}>
                          {formatDateTime(movement.occurredAtUtc)}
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
