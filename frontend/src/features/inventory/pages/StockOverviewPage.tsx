import { useEffect, useState, type CSSProperties } from 'react';
import { Link } from 'react-router-dom';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import {
  useActiveWarehousesQuery,
  useValuedStockQuery
} from '../hooks/useInventoryDashboard';
import {
  formatCurrency,
  formatDateTime,
  formatQuantity,
  formatUnitCost
} from '../inventoryFormatters';

const DEFAULT_PAGE_SIZE = 20;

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

export function StockOverviewPage() {
  const [searchInput, setSearchInput] = useState('');
  const [debouncedSearch, setDebouncedSearch] = useState('');
  const [warehouseId, setWarehouseId] = useState('');
  const [page, setPage] = useState(1);

  useEffect(() => {
    const timer = window.setTimeout(() => {
      setDebouncedSearch(searchInput.trim());
      setPage(1);
    }, 250);

    return () => window.clearTimeout(timer);
  }, [searchInput]);

  const warehousesQuery = useActiveWarehousesQuery();
  const stockQuery = useValuedStockQuery({
    search: debouncedSearch || undefined,
    warehouseId: warehouseId || undefined,
    page,
    pageSize: DEFAULT_PAGE_SIZE
  });

  const data = stockQuery.data;
  const totalCount = data?.totalCount ?? 0;
  const pageSize = data?.pageSize ?? DEFAULT_PAGE_SIZE;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));
  const hasPrevious = page > 1;
  const hasNext = page < totalPages;

  const handleWarehouseChange = (nextWarehouseId: string) => {
    setWarehouseId(nextWarehouseId);
    setPage(1);
  };

  return (
    <div>
      <PageHeader
        title="Stock Overview"
        subtitle="Current valued stock balances across warehouses and storage locations."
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
          <div style={{ display: 'flex', gap: 12, flexWrap: 'wrap', flex: 1 }}>
            <input
              type="search"
              aria-label="Search stock by SKU, product name, or warehouse"
              placeholder="Search SKU, product name, or warehouse..."
              value={searchInput}
              onChange={(e) => setSearchInput(e.target.value)}
              style={{ ...inputStyle, minWidth: 260, flex: '1 1 260px', maxWidth: 400 }}
            />

            <select
              aria-label="Filter by warehouse"
              value={warehouseId}
              onChange={(e) => handleWarehouseChange(e.target.value)}
              style={{ ...inputStyle, minWidth: 200 }}
            >
              <option value="">All Warehouses</option>
              {warehousesQuery.data?.items.map((warehouse) => (
                <option key={warehouse.id} value={warehouse.id}>
                  {warehouse.code} - {warehouse.name}
                </option>
              ))}
            </select>
          </div>

          {stockQuery.isFetching && !stockQuery.isLoading && (
            <span className="badge" aria-live="polite">
              Updating...
            </span>
          )}
        </div>
      </div>

      {stockQuery.isLoading && <LoadingState label="Loading valued stock balances..." />}

      {stockQuery.isError && (
        <ErrorState
          title="Unable to load stock overview"
          message={
            stockQuery.error instanceof Error
              ? stockQuery.error.message
              : 'An unexpected error occurred.'
          }
          onRetry={() => void stockQuery.refetch()}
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
              {debouncedSearch || warehouseId
                ? 'No stock balances match the current filters.'
                : 'No stock balances found.'}
            </div>
          ) : (
            <>
              <div style={{ overflowX: 'auto' }}>
                <table style={{ width: '100%', borderCollapse: 'collapse', minWidth: 760 }}>
                  <thead>
                    <tr>
                      <th style={tableHeaderStyle}>Product</th>
                      <th style={tableHeaderStyle}>Warehouse &amp; Location</th>
                      <th style={{ ...tableHeaderStyle, textAlign: 'right' }}>Quantity on Hand</th>
                      <th style={{ ...tableHeaderStyle, textAlign: 'right' }}>
                        Moving Avg Unit Cost
                      </th>
                      <th style={{ ...tableHeaderStyle, textAlign: 'right' }}>Total Value</th>
                      <th style={tableHeaderStyle}>Updated</th>
                    </tr>
                  </thead>
                  <tbody>
                    {data.items.map((item) => (
                      <tr key={item.balanceId}>
                        <td style={tableCellStyle}>
                          <Link
                            to={`/inventory/products/${item.productId}`}
                            style={{ fontWeight: 600 }}
                          >
                            {item.productSku}
                          </Link>
                          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                            {item.productName}
                          </div>
                        </td>
                        <td style={tableCellStyle}>
                          <span style={{ fontWeight: 500 }}>{item.warehouseCode}</span>
                          {item.storageLocationCode && (
                            <span style={{ color: 'var(--color-text-muted)' }}>
                              {' '}
                              / {item.storageLocationCode}
                            </span>
                          )}
                        </td>
                        <td style={{ ...tableCellStyle, textAlign: 'right', fontWeight: 500 }}>
                          {formatQuantity(item.quantityOnHand)}
                        </td>
                        <td style={{ ...tableCellStyle, textAlign: 'right' }}>
                          {formatUnitCost(item.movingAverageUnitCost, item.currencyCode)}
                        </td>
                        <td style={{ ...tableCellStyle, textAlign: 'right', fontWeight: 600 }}>
                          {formatCurrency(item.totalValue, item.currencyCode)}
                        </td>
                        <td style={{ ...tableCellStyle, whiteSpace: 'nowrap' }}>
                          {formatDateTime(item.updatedAtUtc)}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>

              <div
                style={{
                  display: 'flex',
                  justifyContent: 'space-between',
                  alignItems: 'center',
                  gap: 12,
                  marginTop: 16,
                  flexWrap: 'wrap'
                }}
              >
                <div style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>
                  Page {page} of {totalPages} ({totalCount}{' '}
                  {totalCount === 1 ? 'record' : 'records'})
                </div>
                <div style={{ display: 'flex', gap: 8 }}>
                  <button
                    type="button"
                    className="btn"
                    disabled={!hasPrevious || stockQuery.isFetching}
                    onClick={() => setPage((current) => Math.max(1, current - 1))}
                  >
                    Previous
                  </button>
                  <button
                    type="button"
                    className="btn"
                    disabled={!hasNext || stockQuery.isFetching}
                    onClick={() => setPage((current) => current + 1)}
                  >
                    Next
                  </button>
                </div>
              </div>
            </>
          )}
        </div>
      )}
    </div>
  );
}
