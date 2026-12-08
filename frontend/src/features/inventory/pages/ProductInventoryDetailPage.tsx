import React, { useMemo, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import {
  formatCurrency,
  formatDateTime,
  formatMovementType,
  formatQuantity,
  formatUnitCost
} from '../inventoryFormatters';
import {
  useProductMovements,
  useProductValuation,
  useProductValuationEntries
} from '../hooks/useProductValuation';

type HistoryTab = 'valuation' | 'movements';

const PAGE_SIZE = 20;

const thStyle: React.CSSProperties = {
  textAlign: 'left',
  padding: '10px 12px',
  borderBottom: '1px solid var(--color-border)',
  fontSize: 12,
  fontWeight: 600,
  color: 'var(--color-text-muted)',
  whiteSpace: 'nowrap'
};

const thRightStyle: React.CSSProperties = {
  ...thStyle,
  textAlign: 'right'
};

const tdStyle: React.CSSProperties = {
  padding: '10px 12px',
  borderBottom: '1px solid var(--color-border)',
  verticalAlign: 'middle'
};

const tdRightStyle: React.CSSProperties = {
  ...tdStyle,
  textAlign: 'right',
  fontVariantNumeric: 'tabular-nums'
};

export function ProductInventoryDetailPage() {
  const { productId } = useParams<{ productId: string }>();
  const [activeTab, setActiveTab] = useState<HistoryTab>('valuation');
  const [selectedWarehouseId, setSelectedWarehouseId] = useState<string>('');
  const [entriesPage, setEntriesPage] = useState<number>(1);
  const [movementsPage, setMovementsPage] = useState<number>(1);

  const valuationQuery = useProductValuation(productId);
  const entriesQuery = useProductValuationEntries(productId, {
    warehouseId: selectedWarehouseId || undefined,
    page: entriesPage,
    pageSize: PAGE_SIZE
  });
  const movementsQuery = useProductMovements(productId, {
    warehouseId: selectedWarehouseId || undefined,
    page: movementsPage,
    pageSize: PAGE_SIZE
  });

  const warehouseOptions = useMemo(() => {
    const locations = valuationQuery.data?.locations ?? [];
    const map = new Map<string, { id: string; code: string; name: string }>();
    for (const loc of locations) {
      if (!map.has(loc.warehouseId)) {
        map.set(loc.warehouseId, {
          id: loc.warehouseId,
          code: loc.warehouseCode,
          name: loc.warehouseName
        });
      }
    }
    return Array.from(map.values()).sort((a, b) => a.code.localeCompare(b.code));
  }, [valuationQuery.data?.locations]);

  const warehouseCodeById = useMemo(() => {
    const map = new Map<string, string>();
    for (const w of warehouseOptions) {
      map.set(w.id, w.code);
    }
    return map;
  }, [warehouseOptions]);

  const locationCodeById = useMemo(() => {
    const map = new Map<string, string>();
    for (const loc of valuationQuery.data?.locations ?? []) {
      if (loc.storageLocationId && loc.storageLocationCode) {
        map.set(loc.storageLocationId, loc.storageLocationCode);
      }
    }
    return map;
  }, [valuationQuery.data?.locations]);

  if (!productId) {
    return (
      <ErrorState
        title="Missing product identifier"
        message="No product ID was provided in the route."
      />
    );
  }

  if (valuationQuery.isLoading) {
    return <LoadingState label="Loading product inventory valuation..." />;
  }

  if (valuationQuery.isError) {
    return (
      <ErrorState
        title="Failed to load product valuation"
        message={
          valuationQuery.error instanceof Error
            ? valuationQuery.error.message
            : 'An unexpected error occurred.'
        }
        onRetry={() => void valuationQuery.refetch()}
      />
    );
  }

  const detail = valuationQuery.data;
  if (!detail) {
    return (
      <ErrorState
        title="Product not found"
        message="The requested product could not be found."
      />
    );
  }

  const precision = detail.unitDecimalPrecision;

  const handleWarehouseChange = (warehouseId: string) => {
    setSelectedWarehouseId(warehouseId);
    setEntriesPage(1);
    setMovementsPage(1);
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 20 }}>
      <PageHeader
        title={`${detail.productSku} — ${detail.productName}`}
        subtitle={`Unit of Measure: ${detail.unitAbbreviation} (precision: ${precision})`}
        actions={
          <>
            <Link to="/inventory/stock" className="btn">
              Back to Stock Overview
            </Link>
            <Link to="/inventory/operations" className="btn btn-primary">
              Record Stock Operation
            </Link>
          </>
        }
      />

      {/* Summary KPI Cards */}
      <div
        style={{
          display: 'grid',
          gridTemplateColumns: 'repeat(auto-fit, minmax(210px, 1fr))',
          gap: 16
        }}
      >
        <div className="card">
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)', marginBottom: 6 }}>
            Total Quantity On Hand
          </div>
          <div style={{ fontSize: 22, fontWeight: 700, fontVariantNumeric: 'tabular-nums' }}>
            {formatQuantity(detail.totalQuantityOnHand, precision)}{' '}
            <span style={{ fontSize: 14, fontWeight: 500, color: 'var(--color-text-muted)' }}>
              {detail.unitAbbreviation}
            </span>
          </div>
        </div>

        <div className="card">
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)', marginBottom: 6 }}>
            Weighted Avg. Unit Cost (MAC)
          </div>
          <div style={{ fontSize: 22, fontWeight: 700, fontVariantNumeric: 'tabular-nums' }}>
            {formatUnitCost(detail.weightedAverageUnitCost, detail.currencyCode)}
          </div>
        </div>

        <div className="card">
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)', marginBottom: 6 }}>
            Total Inventory Value
          </div>
          <div style={{ fontSize: 22, fontWeight: 700, fontVariantNumeric: 'tabular-nums' }}>
            {formatCurrency(detail.totalInventoryValue, detail.currencyCode)}
          </div>
        </div>

        <div className="card">
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)', marginBottom: 6 }}>
            Stocked Locations
          </div>
          <div style={{ fontSize: 22, fontWeight: 700 }}>{detail.locations.length}</div>
        </div>
      </div>

      {/* Warehouse & Storage Location Breakdown */}
      <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
        <div
          style={{
            padding: '14px 20px',
            borderBottom: '1px solid var(--color-border)',
            display: 'flex',
            justifyContent: 'space-between',
            alignItems: 'center',
            flexWrap: 'wrap',
            gap: 12
          }}
        >
          <h2 style={{ margin: 0, fontSize: 16 }}>Warehouse &amp; Location Breakdown</h2>
        </div>

        {detail.locations.length === 0 ? (
          <div style={{ padding: 20, color: 'var(--color-text-muted)' }}>
            No stock balances or valuation accounts recorded for this product yet.
          </div>
        ) : (
          <div style={{ overflowX: 'auto' }}>
            <table style={{ width: '100%', borderCollapse: 'collapse' }}>
              <thead>
                <tr>
                  <th style={thStyle}>Warehouse</th>
                  <th style={thStyle}>Storage Location</th>
                  <th style={thRightStyle}>Qty On Hand</th>
                  <th style={thRightStyle}>Moving Avg. Cost</th>
                  <th style={thRightStyle}>Total Value</th>
                  <th style={thStyle}>Last Updated</th>
                </tr>
              </thead>
              <tbody>
                {detail.locations.map((loc) => (
                  <tr key={loc.balanceId}>
                    <td style={tdStyle}>
                      <span style={{ fontWeight: 600 }}>{loc.warehouseCode}</span>
                      <span style={{ color: 'var(--color-text-muted)', marginLeft: 6 }}>
                        {loc.warehouseName}
                      </span>
                    </td>
                    <td style={tdStyle}>
                      {loc.storageLocationCode ? (
                        <>
                          <span style={{ fontWeight: 500 }}>{loc.storageLocationCode}</span>
                          {loc.storageLocationName && (
                            <span style={{ color: 'var(--color-text-muted)', marginLeft: 6 }}>
                              {loc.storageLocationName}
                            </span>
                          )}
                        </>
                      ) : (
                        <span style={{ color: 'var(--color-text-muted)' }}>Unassigned</span>
                      )}
                    </td>
                    <td style={tdRightStyle}>
                      {formatQuantity(loc.quantityOnHand, precision)} {detail.unitAbbreviation}
                    </td>
                    <td style={tdRightStyle}>
                      {formatUnitCost(loc.movingAverageUnitCost, loc.currencyCode)}
                    </td>
                    <td style={{ ...tdRightStyle, fontWeight: 600 }}>
                      {formatCurrency(loc.totalValue, loc.currencyCode)}
                    </td>
                    <td style={{ ...tdStyle, color: 'var(--color-text-muted)', fontSize: 13 }}>
                      {formatDateTime(loc.updatedAtUtc)}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {/* History Tabs: Valuation Ledger & Stock Movements */}
      <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
        <div
          style={{
            padding: '12px 20px',
            borderBottom: '1px solid var(--color-border)',
            display: 'flex',
            justifyContent: 'space-between',
            alignItems: 'center',
            flexWrap: 'wrap',
            gap: 12
          }}
        >
          <div style={{ display: 'flex', gap: 8 }}>
            <button
              type="button"
              className={`btn ${activeTab === 'valuation' ? 'btn-primary' : ''}`}
              onClick={() => setActiveTab('valuation')}
            >
              Valuation Ledger History
            </button>
            <button
              type="button"
              className={`btn ${activeTab === 'movements' ? 'btn-primary' : ''}`}
              onClick={() => setActiveTab('movements')}
            >
              Stock Movement History
            </button>
          </div>

          <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <label
              htmlFor="warehouse-history-filter"
              style={{ fontSize: 13, color: 'var(--color-text-muted)' }}
            >
              Warehouse:
            </label>
            <select
              id="warehouse-history-filter"
              value={selectedWarehouseId}
              onChange={(e) => handleWarehouseChange(e.target.value)}
              style={{
                padding: '6px 10px',
                borderRadius: 'var(--radius-sm)',
                border: '1px solid var(--color-border)',
                background: 'var(--color-surface)',
                color: 'var(--color-text)'
              }}
            >
              <option value="">All Warehouses</option>
              {warehouseOptions.map((w) => (
                <option key={w.id} value={w.id}>
                  {w.code} — {w.name}
                </option>
              ))}
            </select>
          </div>
        </div>

        {activeTab === 'valuation' ? (
          <ValuationLedgerTab
            query={entriesQuery}
            precision={precision}
            unitAbbreviation={detail.unitAbbreviation}
            page={entriesPage}
            onPageChange={setEntriesPage}
          />
        ) : (
          <StockMovementsTab
            query={movementsQuery}
            precision={precision}
            unitAbbreviation={detail.unitAbbreviation}
            warehouseCodeById={warehouseCodeById}
            locationCodeById={locationCodeById}
            page={movementsPage}
            onPageChange={setMovementsPage}
          />
        )}
      </div>
    </div>
  );
}

interface PaginationBarProps {
  page: number;
  pageSize: number;
  totalCount: number;
  onPageChange: (nextPage: number) => void;
}

function PaginationBar({ page, pageSize, totalCount, onPageChange }: PaginationBarProps) {
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));
  return (
    <div
      style={{
        padding: '12px 20px',
        borderTop: '1px solid var(--color-border)',
        display: 'flex',
        justifyContent: 'space-between',
        alignItems: 'center',
        gap: 12,
        flexWrap: 'wrap'
      }}
    >
      <span style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>
        Page {page} of {totalPages} ({totalCount} total)
      </span>
      <div style={{ display: 'flex', gap: 8 }}>
        <button
          type="button"
          className="btn"
          disabled={page <= 1}
          onClick={() => onPageChange(page - 1)}
        >
          Previous
        </button>
        <button
          type="button"
          className="btn"
          disabled={page >= totalPages}
          onClick={() => onPageChange(page + 1)}
        >
          Next
        </button>
      </div>
    </div>
  );
}

interface ValuationLedgerTabProps {
  query: ReturnType<typeof useProductValuationEntries>;
  precision: number;
  unitAbbreviation: string;
  page: number;
  onPageChange: (nextPage: number) => void;
}

function ValuationLedgerTab({
  query,
  precision,
  unitAbbreviation,
  page,
  onPageChange
}: ValuationLedgerTabProps) {
  if (query.isLoading) {
    return (
      <div style={{ padding: 20 }}>
        <LoadingState label="Loading valuation ledger entries..." />
      </div>
    );
  }

  if (query.isError) {
    return (
      <div style={{ padding: 20 }}>
        <ErrorState
          title="Failed to load valuation ledger"
          message={query.error instanceof Error ? query.error.message : 'Unexpected error.'}
          onRetry={() => void query.refetch()}
        />
      </div>
    );
  }

  const data = query.data;
  if (!data || data.items.length === 0) {
    return (
      <div style={{ padding: 20, color: 'var(--color-text-muted)' }}>
        No valuation ledger entries found for this filter.
      </div>
    );
  }

  return (
    <>
      <div style={{ overflowX: 'auto' }}>
        <table style={{ width: '100%', borderCollapse: 'collapse' }}>
          <thead>
            <tr>
              <th style={thStyle}>Effective Date</th>
              <th style={thStyle}>Warehouse / Location</th>
              <th style={thStyle}>Operation</th>
              <th style={thRightStyle}>Qty Change</th>
              <th style={thRightStyle}>Unit Cost</th>
              <th style={thRightStyle}>Value Change</th>
              <th style={thRightStyle}>Resulting Qty</th>
              <th style={thRightStyle}>Resulting Value</th>
              <th style={thRightStyle}>Resulting MAC</th>
              <th style={thStyle}>Reversal</th>
            </tr>
          </thead>
          <tbody>
            {data.items.map((entry) => {
              const isPositiveQty = entry.quantityChange > 0;
              const isPositiveVal = entry.totalValueChange > 0;
              return (
                <tr key={entry.id}>
                  <td style={tdStyle}>
                    <div>{entry.effectiveDate}</div>
                    <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                      {formatDateTime(entry.createdAtUtc)}
                    </div>
                  </td>
                  <td style={tdStyle}>
                    <span style={{ fontWeight: 600 }}>{entry.warehouseCode}</span>
                    {entry.storageLocationCode && (
                      <span style={{ color: 'var(--color-text-muted)' }}>
                        {' / '}
                        {entry.storageLocationCode}
                      </span>
                    )}
                  </td>
                  <td style={tdStyle}>
                    <span className="badge">{formatMovementType(entry.sourceOperationType)}</span>
                  </td>
                  <td
                    style={{
                      ...tdRightStyle,
                      color: isPositiveQty
                        ? 'var(--color-success)'
                        : entry.quantityChange < 0
                          ? 'var(--color-danger)'
                          : 'var(--color-text)'
                    }}
                  >
                    {isPositiveQty ? '+' : ''}
                    {formatQuantity(entry.quantityChange, precision)} {unitAbbreviation}
                  </td>
                  <td style={tdRightStyle}>
                    {formatUnitCost(entry.unitCost, entry.currencyCode)}
                  </td>
                  <td
                    style={{
                      ...tdRightStyle,
                      color: isPositiveVal
                        ? 'var(--color-success)'
                        : entry.totalValueChange < 0
                          ? 'var(--color-danger)'
                          : 'var(--color-text)'
                    }}
                  >
                    {isPositiveVal ? '+' : ''}
                    {formatCurrency(entry.totalValueChange, entry.currencyCode)}
                  </td>
                  <td style={tdRightStyle}>
                    {formatQuantity(entry.resultingQuantity, precision)} {unitAbbreviation}
                  </td>
                  <td style={tdRightStyle}>
                    {formatCurrency(entry.resultingInventoryValue, entry.currencyCode)}
                  </td>
                  <td style={tdRightStyle}>
                    {formatUnitCost(entry.resultingMovingAverageUnitCost, entry.currencyCode)}
                  </td>
                  <td style={tdStyle}>
                    {entry.reversedValuationEntryId ? (
                      <span
                        className="badge"
                        title={`Reverses entry ${entry.reversedValuationEntryId}`}
                        style={{
                          background: 'var(--color-warning-soft)',
                          color: 'var(--color-warning)',
                          fontFamily: 'var(--font-mono)'
                        }}
                      >
                        Rev: {entry.reversedValuationEntryId.slice(0, 8)}
                      </span>
                    ) : (
                      <span style={{ color: 'var(--color-text-muted)' }}>-</span>
                    )}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      <PaginationBar
        page={page}
        pageSize={data.pageSize}
        totalCount={data.totalCount}
        onPageChange={onPageChange}
      />
    </>
  );
}

interface StockMovementsTabProps {
  query: ReturnType<typeof useProductMovements>;
  precision: number;
  unitAbbreviation: string;
  warehouseCodeById: Map<string, string>;
  locationCodeById: Map<string, string>;
  page: number;
  onPageChange: (nextPage: number) => void;
}

function StockMovementsTab({
  query,
  precision,
  unitAbbreviation,
  warehouseCodeById,
  locationCodeById,
  page,
  onPageChange
}: StockMovementsTabProps) {
  if (query.isLoading) {
    return (
      <div style={{ padding: 20 }}>
        <LoadingState label="Loading stock movements..." />
      </div>
    );
  }

  if (query.isError) {
    return (
      <div style={{ padding: 20 }}>
        <ErrorState
          title="Failed to load stock movements"
          message={query.error instanceof Error ? query.error.message : 'Unexpected error.'}
          onRetry={() => void query.refetch()}
        />
      </div>
    );
  }

  const data = query.data;
  if (!data || data.items.length === 0) {
    return (
      <div style={{ padding: 20, color: 'var(--color-text-muted)' }}>
        No stock movements found for this filter.
      </div>
    );
  }

  return (
    <>
      <div style={{ overflowX: 'auto' }}>
        <table style={{ width: '100%', borderCollapse: 'collapse' }}>
          <thead>
            <tr>
              <th style={thStyle}>Occurred At</th>
              <th style={thStyle}>Warehouse / Location</th>
              <th style={thStyle}>Movement Type</th>
              <th style={thRightStyle}>Quantity</th>
              <th style={thStyle}>Reference</th>
              <th style={thStyle}>Reason</th>
              <th style={thStyle}>Reversal</th>
            </tr>
          </thead>
          <tbody>
            {data.items.map((m) => {
              const warehouseLabel = warehouseCodeById.get(m.warehouseId) ?? m.warehouseId.slice(0, 8);
              const locationLabel = m.storageLocationId
                ? (locationCodeById.get(m.storageLocationId) ?? m.storageLocationId.slice(0, 8))
                : null;
              return (
                <tr key={m.id}>
                  <td style={tdStyle}>
                    <div>{formatDateTime(m.occurredAtUtc)}</div>
                    <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                      Recorded: {formatDateTime(m.createdAtUtc)}
                    </div>
                  </td>
                  <td style={tdStyle}>
                    <span style={{ fontWeight: 600 }}>{warehouseLabel}</span>
                    {locationLabel && (
                      <span style={{ color: 'var(--color-text-muted)' }}>
                        {' / '}
                        {locationLabel}
                      </span>
                    )}
                  </td>
                  <td style={tdStyle}>
                    <span className="badge">{formatMovementType(m.movementType)}</span>
                  </td>
                  <td style={tdRightStyle}>
                    {formatQuantity(m.quantity, precision)} {unitAbbreviation}
                  </td>
                  <td style={tdStyle}>
                    {m.referenceNumber ? (
                      <span style={{ fontFamily: 'var(--font-mono)', fontSize: 13 }}>
                        {m.referenceNumber}
                      </span>
                    ) : (
                      <span style={{ color: 'var(--color-text-muted)' }}>-</span>
                    )}
                  </td>
                  <td style={tdStyle}>
                    {m.reason ? (
                      m.reason
                    ) : (
                      <span style={{ color: 'var(--color-text-muted)' }}>-</span>
                    )}
                  </td>
                  <td style={tdStyle}>
                    {m.reversedMovementId ? (
                      <span
                        className="badge"
                        title={`Reverses movement ${m.reversedMovementId}`}
                        style={{
                          background: 'var(--color-warning-soft)',
                          color: 'var(--color-warning)',
                          fontFamily: 'var(--font-mono)'
                        }}
                      >
                        Rev: {m.reversedMovementId.slice(0, 8)}
                      </span>
                    ) : (
                      <span style={{ color: 'var(--color-text-muted)' }}>-</span>
                    )}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      <PaginationBar
        page={page}
        pageSize={data.pageSize}
        totalCount={data.totalCount}
        onPageChange={onPageChange}
      />
    </>
  );
}
