import { useState, type CSSProperties } from 'react';
import { Link } from 'react-router-dom';
import {
  StockMovementType,
  type DetailedStockMovementDto
} from '../../../api/inventoryTypes';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import {
  useDetailedMovementsQuery,
  useMovementProductsQuery,
  useMovementWarehousesQuery,
  useWarehouseLocationsQuery
} from '../hooks/useMovementsAndReconciliation';
import {
  formatCurrency,
  formatDateTime,
  formatMovementType,
  formatQuantity,
  formatUnitCost
} from '../inventoryFormatters';

const DEFAULT_PAGE_SIZE = 20;

const MOVEMENT_TYPE_OPTIONS: StockMovementType[] = [
  StockMovementType.OpeningBalance,
  StockMovementType.Receipt,
  StockMovementType.Issue,
  StockMovementType.AdjustmentIn,
  StockMovementType.AdjustmentOut,
  StockMovementType.TransferOut,
  StockMovementType.TransferIn
];

const inputStyle: CSSProperties = {
  padding: '8px 12px',
  borderRadius: 'var(--radius-sm)',
  border: '1px solid var(--color-border)',
  background: 'var(--color-surface)',
  color: 'var(--color-text)',
  minHeight: 36
};

const fieldLabelStyle: CSSProperties = {
  display: 'block',
  fontSize: 12,
  fontWeight: 600,
  color: 'var(--color-text-muted)',
  marginBottom: 4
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

function toUtcRangeStart(dateValue: string): string | undefined {
  if (!dateValue) {
    return undefined;
  }
  const parsed = new Date(`${dateValue}T00:00:00`);
  return Number.isNaN(parsed.getTime()) ? undefined : parsed.toISOString();
}

function toUtcRangeEnd(dateValue: string): string | undefined {
  if (!dateValue) {
    return undefined;
  }
  const parsed = new Date(`${dateValue}T23:59:59.999`);
  return Number.isNaN(parsed.getTime()) ? undefined : parsed.toISOString();
}

function isOutboundMovement(type: StockMovementType): boolean {
  return (
    type === StockMovementType.Issue ||
    type === StockMovementType.AdjustmentOut ||
    type === StockMovementType.TransferOut
  );
}

export function StockMovementsPage() {
  const [productId, setProductId] = useState('');
  const [warehouseId, setWarehouseId] = useState('');
  const [locationId, setLocationId] = useState('');
  const [movementType, setMovementType] = useState('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [page, setPage] = useState(1);
  const [selectedMovement, setSelectedMovement] = useState<DetailedStockMovementDto | null>(null);

  const productsQuery = useMovementProductsQuery();
  const warehousesQuery = useMovementWarehousesQuery();
  const locationsQuery = useWarehouseLocationsQuery(warehouseId || undefined);

  const parsedMovementType = movementType
    ? (Number(movementType) as StockMovementType)
    : undefined;

  const movementsQuery = useDetailedMovementsQuery({
    productId: productId || undefined,
    warehouseId: warehouseId || undefined,
    locationId: locationId || undefined,
    movementType: parsedMovementType,
    fromUtc: toUtcRangeStart(fromDate),
    toUtc: toUtcRangeEnd(toDate),
    page,
    pageSize: DEFAULT_PAGE_SIZE
  });

  const data = movementsQuery.data;
  const totalCount = data?.totalCount ?? 0;
  const pageSize = data?.pageSize ?? DEFAULT_PAGE_SIZE;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));
  const hasFilters = Boolean(
    productId || warehouseId || locationId || movementType || fromDate || toDate
  );

  const handleWarehouseChange = (nextWarehouseId: string) => {
    setWarehouseId(nextWarehouseId);
    setLocationId('');
    setPage(1);
  };

  const handleClearFilters = () => {
    setProductId('');
    setWarehouseId('');
    setLocationId('');
    setMovementType('');
    setFromDate('');
    setToDate('');
    setPage(1);
  };

  return (
    <div>
      <PageHeader
        title="Stock Movements"
        subtitle="Audit immutable stock ledger entries, valuation impacts, and transfer/reversal links."
      />

      <div className="card" style={{ marginBottom: 16 }}>
        <div
          style={{
            display: 'grid',
            gridTemplateColumns: 'repeat(auto-fit, minmax(180px, 1fr))',
            gap: 12,
            alignItems: 'end'
          }}
        >
          <div>
            <label htmlFor="movements-product-filter" style={fieldLabelStyle}>
              Product
            </label>
            <select
              id="movements-product-filter"
              value={productId}
              onChange={(e) => {
                setProductId(e.target.value);
                setPage(1);
              }}
              style={{ ...inputStyle, width: '100%' }}
            >
              <option value="">All Products</option>
              {productsQuery.data?.items.map((product) => (
                <option key={product.id} value={product.id}>
                  {product.sku} - {product.name}
                </option>
              ))}
            </select>
          </div>

          <div>
            <label htmlFor="movements-warehouse-filter" style={fieldLabelStyle}>
              Warehouse
            </label>
            <select
              id="movements-warehouse-filter"
              value={warehouseId}
              onChange={(e) => handleWarehouseChange(e.target.value)}
              style={{ ...inputStyle, width: '100%' }}
            >
              <option value="">All Warehouses</option>
              {warehousesQuery.data?.items.map((warehouse) => (
                <option key={warehouse.id} value={warehouse.id}>
                  {warehouse.code} - {warehouse.name}
                </option>
              ))}
            </select>
          </div>

          <div>
            <label htmlFor="movements-location-filter" style={fieldLabelStyle}>
              Storage Location
            </label>
            <select
              id="movements-location-filter"
              value={locationId}
              disabled={!warehouseId}
              onChange={(e) => {
                setLocationId(e.target.value);
                setPage(1);
              }}
              style={{ ...inputStyle, width: '100%' }}
            >
              <option value="">
                {warehouseId ? 'All Locations' : 'Select a warehouse first'}
              </option>
              {locationsQuery.data?.items.map((location) => (
                <option key={location.id} value={location.id}>
                  {location.code} - {location.name}
                </option>
              ))}
            </select>
          </div>

          <div>
            <label htmlFor="movements-type-filter" style={fieldLabelStyle}>
              Movement Type
            </label>
            <select
              id="movements-type-filter"
              value={movementType}
              onChange={(e) => {
                setMovementType(e.target.value);
                setPage(1);
              }}
              style={{ ...inputStyle, width: '100%' }}
            >
              <option value="">All Movement Types</option>
              {MOVEMENT_TYPE_OPTIONS.map((type) => (
                <option key={type} value={String(type)}>
                  {formatMovementType(type)}
                </option>
              ))}
            </select>
          </div>

          <div>
            <label htmlFor="movements-from-date" style={fieldLabelStyle}>
              From Date
            </label>
            <input
              id="movements-from-date"
              type="date"
              value={fromDate}
              onChange={(e) => {
                setFromDate(e.target.value);
                setPage(1);
              }}
              style={{ ...inputStyle, width: '100%' }}
            />
          </div>

          <div>
            <label htmlFor="movements-to-date" style={fieldLabelStyle}>
              To Date
            </label>
            <input
              id="movements-to-date"
              type="date"
              value={toDate}
              onChange={(e) => {
                setToDate(e.target.value);
                setPage(1);
              }}
              style={{ ...inputStyle, width: '100%' }}
            />
          </div>

          <div style={{ display: 'flex', gap: 8, alignItems: 'center' }}>
            <button
              type="button"
              className="btn"
              onClick={handleClearFilters}
              disabled={!hasFilters}
            >
              Clear Filters
            </button>
            {movementsQuery.isFetching && !movementsQuery.isLoading && (
              <span className="badge" aria-live="polite">
                Updating...
              </span>
            )}
          </div>
        </div>
      </div>

      {movementsQuery.isLoading && <LoadingState label="Loading stock movements..." />}

      {movementsQuery.isError && (
        <ErrorState
          title="Unable to load stock movements"
          message={
            movementsQuery.error instanceof Error
              ? movementsQuery.error.message
              : 'An unexpected error occurred.'
          }
          onRetry={() => void movementsQuery.refetch()}
        />
      )}

      {data && (
        <div className="card">
          {data.items.length === 0 ? (
            <div
              style={{
                padding: '28px 12px',
                textAlign: 'center',
                color: 'var(--color-text-muted)'
              }}
            >
              No stock movements match the selected filters.
            </div>
          ) : (
            <div style={{ overflowX: 'auto' }}>
              <table style={{ width: '100%', borderCollapse: 'collapse' }}>
                <thead>
                  <tr>
                    <th style={tableHeaderStyle}>Occurred At</th>
                    <th style={tableHeaderStyle}>Product</th>
                    <th style={tableHeaderStyle}>Type</th>
                    <th style={tableHeaderStyle}>Warehouse / Location</th>
                    <th style={{ ...tableHeaderStyle, textAlign: 'right' }}>Quantity</th>
                    <th style={{ ...tableHeaderStyle, textAlign: 'right' }}>Unit Cost</th>
                    <th style={{ ...tableHeaderStyle, textAlign: 'right' }}>Value Change</th>
                    <th style={tableHeaderStyle}>Reference</th>
                    <th style={{ ...tableHeaderStyle, textAlign: 'right' }}>Actions</th>
                  </tr>
                </thead>
                <tbody>
                  {data.items.map((movement) => {
                    const outbound = isOutboundMovement(movement.movementType);
                    return (
                      <tr key={movement.id}>
                        <td style={tableCellStyle}>{formatDateTime(movement.occurredAtUtc)}</td>
                        <td style={tableCellStyle}>
                          <Link
                            to={`/inventory/products/${movement.productId}`}
                            style={{ fontWeight: 600 }}
                          >
                            {movement.productSku || movement.productId}
                          </Link>
                          {movement.productName && (
                            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                              {movement.productName}
                            </div>
                          )}
                        </td>
                        <td style={tableCellStyle}>
                          <span className="badge">{formatMovementType(movement.movementType)}</span>
                        </td>
                        <td style={tableCellStyle}>
                          <span>{movement.warehouseCode || movement.warehouseId}</span>
                          {movement.storageLocationCode && (
                            <span style={{ color: 'var(--color-text-muted)' }}>
                              {' '}
                              / {movement.storageLocationCode}
                            </span>
                          )}
                        </td>
                        <td
                          style={{
                            ...tableCellStyle,
                            textAlign: 'right',
                            fontWeight: 600,
                            color: outbound ? 'var(--color-danger)' : 'var(--color-text)'
                          }}
                        >
                          {outbound ? '-' : '+'}
                          {formatQuantity(movement.quantity)}
                        </td>
                        <td style={{ ...tableCellStyle, textAlign: 'right' }}>
                          {formatUnitCost(movement.unitCost, movement.currencyCode)}
                        </td>
                        <td style={{ ...tableCellStyle, textAlign: 'right' }}>
                          {formatCurrency(movement.totalValueChange, movement.currencyCode)}
                        </td>
                        <td style={tableCellStyle}>{movement.referenceNumber || '-'}</td>
                        <td style={{ ...tableCellStyle, textAlign: 'right' }}>
                          <button
                            type="button"
                            className="btn"
                            onClick={() => setSelectedMovement(movement)}
                          >
                            Inspect
                          </button>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}

          <div
            style={{
              display: 'flex',
              justifyContent: 'space-between',
              alignItems: 'center',
              marginTop: 16,
              paddingTop: 12,
              borderTop: '1px solid var(--color-border)',
              flexWrap: 'wrap',
              gap: 12
            }}
          >
            <span style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>
              Page {page} of {totalPages} ({totalCount} total{' '}
              {totalCount === 1 ? 'movement' : 'movements'})
            </span>

            <div style={{ display: 'flex', gap: 8 }}>
              <button
                type="button"
                className="btn"
                disabled={page <= 1}
                onClick={() => setPage((p) => Math.max(1, p - 1))}
              >
                Previous
              </button>
              <button
                type="button"
                className="btn"
                disabled={page >= totalPages}
                onClick={() => setPage((p) => p + 1)}
              >
                Next
              </button>
            </div>
          </div>
        </div>
      )}

      {selectedMovement && (
        <div
          role="dialog"
          aria-modal="true"
          aria-labelledby="movement-detail-title"
          style={{
            position: 'fixed',
            inset: 0,
            background: 'rgba(15, 23, 42, 0.45)',
            display: 'flex',
            justifyContent: 'flex-end',
            zIndex: 50
          }}
          onClick={() => setSelectedMovement(null)}
        >
          <div
            className="card"
            style={{
              width: '100%',
              maxWidth: 460,
              height: '100%',
              borderRadius: 0,
              overflowY: 'auto',
              display: 'flex',
              flexDirection: 'column',
              gap: 16
            }}
            onClick={(e) => e.stopPropagation()}
          >
            <div
              style={{
                display: 'flex',
                justifyContent: 'space-between',
                alignItems: 'center',
                borderBottom: '1px solid var(--color-border)',
                paddingBottom: 12
              }}
            >
              <div>
                <h2 id="movement-detail-title" style={{ margin: 0, fontSize: 18 }}>
                  Movement Details
                </h2>
                <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                  {formatMovementType(selectedMovement.movementType)}
                </div>
              </div>
              <button
                type="button"
                className="btn"
                onClick={() => setSelectedMovement(null)}
              >
                Close
              </button>
            </div>

            <dl
              style={{
                margin: 0,
                display: 'grid',
                gridTemplateColumns: '140px 1fr',
                rowGap: 10,
                columnGap: 12,
                fontSize: 13
              }}
            >
              <dt style={{ color: 'var(--color-text-muted)' }}>Movement ID</dt>
              <dd style={{ margin: 0, wordBreak: 'break-all', fontFamily: 'monospace' }}>
                {selectedMovement.id}
              </dd>

              <dt style={{ color: 'var(--color-text-muted)' }}>Product</dt>
              <dd style={{ margin: 0 }}>
                <Link to={`/inventory/products/${selectedMovement.productId}`}>
                  {selectedMovement.productSku || selectedMovement.productId}
                  {selectedMovement.productName ? ` - ${selectedMovement.productName}` : ''}
                </Link>
              </dd>

              <dt style={{ color: 'var(--color-text-muted)' }}>Warehouse / Loc</dt>
              <dd style={{ margin: 0 }}>
                {selectedMovement.warehouseCode || selectedMovement.warehouseId}
                {selectedMovement.storageLocationCode
                  ? ` / ${selectedMovement.storageLocationCode}`
                  : ''}
              </dd>

              <dt style={{ color: 'var(--color-text-muted)' }}>Quantity</dt>
              <dd style={{ margin: 0, fontWeight: 600 }}>
                {formatQuantity(selectedMovement.quantity)}
              </dd>

              <dt style={{ color: 'var(--color-text-muted)' }}>Unit Cost</dt>
              <dd style={{ margin: 0 }}>
                {formatUnitCost(selectedMovement.unitCost, selectedMovement.currencyCode)}
              </dd>

              <dt style={{ color: 'var(--color-text-muted)' }}>Value Change</dt>
              <dd style={{ margin: 0 }}>
                {formatCurrency(
                  selectedMovement.totalValueChange,
                  selectedMovement.currencyCode
                )}
              </dd>

              <dt style={{ color: 'var(--color-text-muted)' }}>Reference</dt>
              <dd style={{ margin: 0 }}>{selectedMovement.referenceNumber || '-'}</dd>

              <dt style={{ color: 'var(--color-text-muted)' }}>Reason</dt>
              <dd style={{ margin: 0 }}>{selectedMovement.reason || '-'}</dd>

              <dt style={{ color: 'var(--color-text-muted)' }}>Transfer Group ID</dt>
              <dd style={{ margin: 0, wordBreak: 'break-all', fontFamily: 'monospace' }}>
                {selectedMovement.transferGroupId || '-'}
              </dd>

              <dt style={{ color: 'var(--color-text-muted)' }}>Reversed Movement</dt>
              <dd style={{ margin: 0, wordBreak: 'break-all', fontFamily: 'monospace' }}>
                {selectedMovement.reversedMovementId || '-'}
              </dd>

              <dt style={{ color: 'var(--color-text-muted)' }}>Occurred At</dt>
              <dd style={{ margin: 0 }}>{formatDateTime(selectedMovement.occurredAtUtc)}</dd>

              <dt style={{ color: 'var(--color-text-muted)' }}>Created At</dt>
              <dd style={{ margin: 0 }}>{formatDateTime(selectedMovement.createdAtUtc)}</dd>
            </dl>
          </div>
        </div>
      )}
    </div>
  );
}
