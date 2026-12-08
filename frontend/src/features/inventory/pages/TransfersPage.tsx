import React, { useMemo, useState } from 'react';
import {
  StockMovementDto,
  StockMovementType,
  TransferOperationResult
} from '../../../api/inventoryTypes';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import {
  useActiveProductsQuery,
  useProductValuationQuery,
  useReverseTransferMutation,
  useStorageLocationsQuery,
  useTransferMovementsQuery,
  useTransferStockMutation,
  useWarehousesQuery
} from '../hooks/useWarehousesAndTransfers';
import {
  formatCurrency,
  formatDateTime,
  formatMovementType,
  formatQuantity,
  formatUnitCost
} from '../inventoryFormatters';

type TransferHistoryFilter =
  | 'all'
  | StockMovementType.TransferOut
  | StockMovementType.TransferIn;

const inputStyle: React.CSSProperties = {
  width: '100%',
  padding: '8px 10px',
  borderRadius: 'var(--radius-sm)',
  border: '1px solid var(--color-border)',
  background: 'var(--color-surface)',
  color: 'var(--color-text)'
};

const labelStyle: React.CSSProperties = {
  display: 'block',
  fontWeight: 500,
  marginBottom: 4,
  fontSize: 13
};

function getErrorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    return error.detail || error.title || error.message;
  }
  if (error instanceof Error) {
    return error.message;
  }
  return 'An unexpected error occurred.';
}

export function TransfersPage() {
  const [productId, setProductId] = useState('');
  const [sourceWarehouseId, setSourceWarehouseId] = useState('');
  const [sourceLocationId, setSourceLocationId] = useState('');
  const [destinationWarehouseId, setDestinationWarehouseId] = useState('');
  const [destinationLocationId, setDestinationLocationId] = useState('');
  const [quantity, setQuantity] = useState('');
  const [referenceNumber, setReferenceNumber] = useState('');
  const [reason, setReason] = useState('');
  const [formError, setFormError] = useState<string | null>(null);
  const [lastResult, setLastResult] = useState<TransferOperationResult | null>(null);

  const [historyFilter, setHistoryFilter] = useState<TransferHistoryFilter>('all');
  const [historyPage, setHistoryPage] = useState(1);
  const historyPageSize = 20;

  const [reversingMovement, setReversingMovement] = useState<StockMovementDto | null>(null);
  const [reverseReason, setReverseReason] = useState('');
  const [reverseReference, setReverseReference] = useState('');
  const [reverseError, setReverseError] = useState<string | null>(null);
  const [reverseResult, setReverseResult] = useState<TransferOperationResult | null>(null);

  const productsQuery = useActiveProductsQuery();
  const warehousesQuery = useWarehousesQuery({ isActive: true, page: 1, pageSize: 100 });

  const sourceLocationsQuery = useStorageLocationsQuery(
    sourceWarehouseId || undefined,
    { isActive: true, page: 1, pageSize: 100 }
  );
  const destinationLocationsQuery = useStorageLocationsQuery(
    destinationWarehouseId || undefined,
    { isActive: true, page: 1, pageSize: 100 }
  );

  const valuationQuery = useProductValuationQuery(productId || undefined);
  const transferMutation = useTransferStockMutation();
  const reverseMutation = useReverseTransferMutation();
  const historyQuery = useTransferMovementsQuery({
    filter: historyFilter,
    page: historyPage,
    pageSize: historyPageSize
  });

  const products = productsQuery.data?.items ?? [];
  const warehouses = warehousesQuery.data?.items ?? [];
  const sourceLocations = sourceLocationsQuery.data?.items ?? [];
  const destinationLocations = destinationLocationsQuery.data?.items ?? [];

  const productMap = useMemo(
    () => new Map(products.map((p) => [p.id, p])),
    [products]
  );
  const warehouseMap = useMemo(
    () => new Map(warehouses.map((w) => [w.id, w])),
    [warehouses]
  );

  const selectedProduct = productId ? productMap.get(productId) : undefined;

  const sourceLocationValuation = useMemo(() => {
    if (!valuationQuery.data || !sourceWarehouseId) {
      return undefined;
    }
    return valuationQuery.data.locations.find(
      (loc) =>
        loc.warehouseId === sourceWarehouseId &&
        (loc.storageLocationId ?? '') === sourceLocationId
    );
  }, [valuationQuery.data, sourceWarehouseId, sourceLocationId]);

  const parsedQty = Number(quantity);
  const hasValidQty = Number.isFinite(parsedQty) && parsedQty > 0;
  const estimatedValue =
    hasValidQty && sourceLocationValuation
      ? parsedQty * sourceLocationValuation.movingAverageUnitCost
      : null;

  const handleProductChange = (nextProductId: string) => {
    setProductId(nextProductId);
    setFormError(null);
  };

  const handleSourceWarehouseChange = (nextWarehouseId: string) => {
    setSourceWarehouseId(nextWarehouseId);
    setSourceLocationId('');
    setFormError(null);
  };

  const handleDestinationWarehouseChange = (nextWarehouseId: string) => {
    setDestinationWarehouseId(nextWarehouseId);
    setDestinationLocationId('');
    setFormError(null);
  };

  const handleTransferSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setFormError(null);
    setLastResult(null);

    if (!productId) {
      setFormError('Please select a product.');
      return;
    }
    if (!sourceWarehouseId) {
      setFormError('Please select a source warehouse.');
      return;
    }
    if (!destinationWarehouseId) {
      setFormError('Please select a destination warehouse.');
      return;
    }
    if (
      sourceWarehouseId === destinationWarehouseId &&
      sourceLocationId === destinationLocationId
    ) {
      setFormError('Source and destination warehouse/location cannot be the same.');
      return;
    }
    if (!hasValidQty) {
      setFormError('Quantity must be greater than zero.');
      return;
    }

    try {
      const result = await transferMutation.mutateAsync({
        productId,
        sourceWarehouseId,
        sourceStorageLocationId: sourceLocationId || null,
        destinationWarehouseId,
        destinationStorageLocationId: destinationLocationId || null,
        quantity: parsedQty,
        referenceNumber: referenceNumber.trim() || null,
        reason: reason.trim() || null,
        occurredAtUtc: null
      });
      setLastResult(result);
      setQuantity('');
      setReferenceNumber('');
      setReason('');
    } catch (err) {
      setFormError(getErrorMessage(err));
    }
  };

  const openReversePrompt = (movement: StockMovementDto) => {
    setReversingMovement(movement);
    setReverseReason('');
    setReverseReference('');
    setReverseError(null);
  };

  const handleReverseSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!reversingMovement?.transferGroupId) {
      return;
    }

    const trimmedReason = reverseReason.trim();
    if (!trimmedReason) {
      setReverseError('A reversal reason is required.');
      return;
    }

    setReverseError(null);
    try {
      const result = await reverseMutation.mutateAsync({
        transferGroupId: reversingMovement.transferGroupId,
        req: {
          reason: trimmedReason,
          referenceNumber: reverseReference.trim() || null,
          occurredAtUtc: null
        }
      });
      setReverseResult(result);
      setReversingMovement(null);
      setReverseReason('');
      setReverseReference('');
    } catch (err) {
      setReverseError(getErrorMessage(err));
    }
  };

  const historyData = historyQuery.data;
  const historyTotalPages = historyData
    ? Math.max(1, Math.ceil(historyData.totalCount / historyData.pageSize))
    : 1;

  return (
    <div>
      <PageHeader
        title="Stock Transfers"
        subtitle="Transfer valued inventory between warehouses and storage locations."
      />

      <div
        style={{
          display: 'grid',
          gridTemplateColumns: 'repeat(auto-fit, minmax(320px, 1fr))',
          gap: 16,
          marginBottom: 20,
          alignItems: 'start'
        }}
      >
        <div className="card">
          <h2 style={{ margin: '0 0 12px', fontSize: 16 }}>New Stock Transfer</h2>
          {formError && (
            <div className="alert-error" role="alert" style={{ marginBottom: 12 }}>
              {formError}
            </div>
          )}
          <form onSubmit={handleTransferSubmit}>
            <div style={{ marginBottom: 12 }}>
              <label htmlFor="tx-product" style={labelStyle}>
                Product *
              </label>
              <select
                id="tx-product"
                style={inputStyle}
                value={productId}
                onChange={(e) => handleProductChange(e.target.value)}
                required
              >
                <option value="">Select a product...</option>
                {products.map((p) => (
                  <option key={p.id} value={p.id}>
                    {p.sku} — {p.name} ({p.unitAbbreviation})
                  </option>
                ))}
              </select>
            </div>

            <div
              style={{
                display: 'grid',
                gridTemplateColumns: '1fr 1fr',
                gap: 12,
                marginBottom: 12
              }}
            >
              <div>
                <label htmlFor="tx-src-wh" style={labelStyle}>
                  Source Warehouse *
                </label>
                <select
                  id="tx-src-wh"
                  style={inputStyle}
                  value={sourceWarehouseId}
                  onChange={(e) => handleSourceWarehouseChange(e.target.value)}
                  required
                >
                  <option value="">Select source...</option>
                  {warehouses.map((w) => (
                    <option key={w.id} value={w.id}>
                      {w.code} — {w.name}
                    </option>
                  ))}
                </select>
              </div>
              <div>
                <label htmlFor="tx-src-loc" style={labelStyle}>
                  Source Location
                </label>
                <select
                  id="tx-src-loc"
                  style={inputStyle}
                  value={sourceLocationId}
                  onChange={(e) => setSourceLocationId(e.target.value)}
                  disabled={!sourceWarehouseId}
                >
                  <option value="">Unassigned / Warehouse level</option>
                  {sourceLocations.map((l) => (
                    <option key={l.id} value={l.id}>
                      {l.code} — {l.name}
                    </option>
                  ))}
                </select>
              </div>
            </div>

            <div
              style={{
                display: 'grid',
                gridTemplateColumns: '1fr 1fr',
                gap: 12,
                marginBottom: 12
              }}
            >
              <div>
                <label htmlFor="tx-dst-wh" style={labelStyle}>
                  Destination Warehouse *
                </label>
                <select
                  id="tx-dst-wh"
                  style={inputStyle}
                  value={destinationWarehouseId}
                  onChange={(e) => handleDestinationWarehouseChange(e.target.value)}
                  required
                >
                  <option value="">Select destination...</option>
                  {warehouses.map((w) => (
                    <option key={w.id} value={w.id}>
                      {w.code} — {w.name}
                    </option>
                  ))}
                </select>
              </div>
              <div>
                <label htmlFor="tx-dst-loc" style={labelStyle}>
                  Destination Location
                </label>
                <select
                  id="tx-dst-loc"
                  style={inputStyle}
                  value={destinationLocationId}
                  onChange={(e) => setDestinationLocationId(e.target.value)}
                  disabled={!destinationWarehouseId}
                >
                  <option value="">Unassigned / Warehouse level</option>
                  {destinationLocations.map((l) => (
                    <option key={l.id} value={l.id}>
                      {l.code} — {l.name}
                    </option>
                  ))}
                </select>
              </div>
            </div>

            <div
              style={{
                display: 'grid',
                gridTemplateColumns: '1fr 1fr',
                gap: 12,
                marginBottom: 12
              }}
            >
              <div>
                <label htmlFor="tx-qty" style={labelStyle}>
                  Quantity *
                </label>
                <input
                  id="tx-qty"
                  type="number"
                  step="any"
                  min="0.000001"
                  style={inputStyle}
                  value={quantity}
                  onChange={(e) => setQuantity(e.target.value)}
                  placeholder="0.00"
                  required
                />
              </div>
              <div>
                <label htmlFor="tx-ref" style={labelStyle}>
                  Reference Number
                </label>
                <input
                  id="tx-ref"
                  type="text"
                  style={inputStyle}
                  value={referenceNumber}
                  onChange={(e) => setReferenceNumber(e.target.value)}
                  placeholder="e.g. TR-2026-001"
                />
              </div>
            </div>

            <div style={{ marginBottom: 14 }}>
              <label htmlFor="tx-reason" style={labelStyle}>
                Reason
              </label>
              <input
                id="tx-reason"
                type="text"
                style={inputStyle}
                value={reason}
                onChange={(e) => setReason(e.target.value)}
                placeholder="Optional transfer notes"
              />
            </div>

            <button
              type="submit"
              className="btn btn-primary"
              disabled={transferMutation.isPending}
            >
              {transferMutation.isPending ? 'Transferring...' : 'Submit Transfer'}
            </button>
          </form>
        </div>

        <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
          <div className="card">
            <h2 style={{ margin: '0 0 10px', fontSize: 16 }}>Transfer Value Preview</h2>
            {!productId || !sourceWarehouseId ? (
              <p style={{ margin: 0, color: 'var(--color-text-muted)' }}>
                Select a product and source warehouse to preview on-hand quantity, moving
                average unit cost, and estimated transfer value.
              </p>
            ) : valuationQuery.isLoading ? (
              <p style={{ margin: 0, color: 'var(--color-text-muted)' }}>
                Loading source valuation...
              </p>
            ) : valuationQuery.isError ? (
              <ErrorState
                title="Valuation unavailable"
                message={getErrorMessage(valuationQuery.error)}
              />
            ) : !sourceLocationValuation ? (
              <p style={{ margin: 0, color: 'var(--color-text-muted)' }}>
                No valued stock balance found at the selected source warehouse/location.
              </p>
            ) : (
              <div style={{ display: 'grid', gap: 10 }}>
                <div style={{ display: 'flex', justifyContent: 'space-between' }}>
                  <span style={{ color: 'var(--color-text-muted)' }}>Source On-Hand</span>
                  <strong>
                    {formatQuantity(
                      sourceLocationValuation.quantityOnHand,
                      selectedProduct?.unitDecimalPrecision ?? 2
                    )}{' '}
                    {selectedProduct?.unitAbbreviation ?? ''}
                  </strong>
                </div>
                <div style={{ display: 'flex', justifyContent: 'space-between' }}>
                  <span style={{ color: 'var(--color-text-muted)' }}>
                    Source Moving Avg Unit Cost
                  </span>
                  <strong>
                    {formatUnitCost(
                      sourceLocationValuation.movingAverageUnitCost,
                      sourceLocationValuation.currencyCode
                    )}
                  </strong>
                </div>
                <div
                  style={{
                    display: 'flex',
                    justifyContent: 'space-between',
                    paddingTop: 10,
                    borderTop: '1px solid var(--color-border)'
                  }}
                >
                  <span style={{ color: 'var(--color-text-muted)' }}>
                    Estimated Transferred Value
                  </span>
                  <strong>
                    {estimatedValue !== null
                      ? formatCurrency(
                          estimatedValue,
                          sourceLocationValuation.currencyCode
                        )
                      : '-'}
                  </strong>
                </div>
              </div>
            )}
          </div>

          {lastResult && (
            <div
              className="card"
              style={{
                borderColor: 'var(--color-success)',
                background: 'var(--color-success-soft)'
              }}
            >
              <h2 style={{ margin: '0 0 10px', fontSize: 16, color: 'var(--color-success)' }}>
                Transfer Completed
              </h2>
              <div style={{ display: 'grid', gap: 6, fontSize: 13 }}>
                <div>
                  <strong>Transfer Group ID:</strong>{' '}
                  <span style={{ fontFamily: 'var(--font-mono)' }}>
                    {lastResult.transferGroupId}
                  </span>
                </div>
                <div>
                  <strong>Source Balance On Hand:</strong>{' '}
                  {formatQuantity(lastResult.sourceBalanceOnHand)}
                </div>
                <div>
                  <strong>Destination Balance On Hand:</strong>{' '}
                  {formatQuantity(lastResult.destinationBalanceOnHand)}
                </div>
                <div>
                  <strong>Transferred Value:</strong>{' '}
                  {formatCurrency(lastResult.transferredValue, lastResult.currencyCode)}
                </div>
                <div>
                  <strong>Occurred At:</strong> {formatDateTime(lastResult.occurredAtUtc)}
                </div>
              </div>
            </div>
          )}

          {reverseResult && (
            <div
              className="card"
              style={{
                borderColor: 'var(--color-success)',
                background: 'var(--color-success-soft)'
              }}
            >
              <h2 style={{ margin: '0 0 10px', fontSize: 16, color: 'var(--color-success)' }}>
                Transfer Reversed
              </h2>
              <div style={{ display: 'grid', gap: 6, fontSize: 13 }}>
                <div>
                  <strong>Reversal Group ID:</strong>{' '}
                  <span style={{ fontFamily: 'var(--font-mono)' }}>
                    {reverseResult.transferGroupId}
                  </span>
                </div>
                <div>
                  <strong>Source Balance On Hand:</strong>{' '}
                  {formatQuantity(reverseResult.sourceBalanceOnHand)}
                </div>
                <div>
                  <strong>Destination Balance On Hand:</strong>{' '}
                  {formatQuantity(reverseResult.destinationBalanceOnHand)}
                </div>
                <div>
                  <strong>Reversed Value:</strong>{' '}
                  {formatCurrency(reverseResult.transferredValue, reverseResult.currencyCode)}
                </div>
              </div>
            </div>
          )}
        </div>
      </div>

      {reversingMovement && (
        <div
          className="card"
          style={{
            marginBottom: 20,
            borderColor: 'var(--color-warning)',
            background: 'var(--color-warning-soft)'
          }}
        >
          <h2 style={{ margin: '0 0 8px', fontSize: 16 }}>
            Reverse Transfer ({reversingMovement.transferGroupId})
          </h2>
          {reverseError && (
            <div className="alert-error" role="alert" style={{ marginBottom: 10 }}>
              {reverseError}
            </div>
          )}
          <form onSubmit={handleReverseSubmit}>
            <div
              style={{
                display: 'grid',
                gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))',
                gap: 12,
                marginBottom: 12
              }}
            >
              <div>
                <label htmlFor="rev-reason" style={labelStyle}>
                  Reversal Reason *
                </label>
                <input
                  id="rev-reason"
                  type="text"
                  style={inputStyle}
                  value={reverseReason}
                  onChange={(e) => setReverseReason(e.target.value)}
                  placeholder="Why is this transfer being reversed?"
                  required
                />
              </div>
              <div>
                <label htmlFor="rev-ref" style={labelStyle}>
                  Reference Number
                </label>
                <input
                  id="rev-ref"
                  type="text"
                  style={inputStyle}
                  value={reverseReference}
                  onChange={(e) => setReverseReference(e.target.value)}
                  placeholder="Optional reversal reference"
                />
              </div>
            </div>
            <div style={{ display: 'flex', gap: 8 }}>
              <button
                type="submit"
                className="btn btn-primary"
                disabled={reverseMutation.isPending}
              >
                {reverseMutation.isPending ? 'Reversing...' : 'Confirm Reversal'}
              </button>
              <button
                type="button"
                className="btn"
                onClick={() => {
                  setReversingMovement(null);
                  setReverseError(null);
                }}
              >
                Cancel
              </button>
            </div>
          </form>
        </div>
      )}

      <div className="card">
        <div
          style={{
            display: 'flex',
            justifyContent: 'space-between',
            alignItems: 'center',
            gap: 12,
            marginBottom: 16,
            flexWrap: 'wrap'
          }}
        >
          <h2 style={{ margin: 0, fontSize: 16 }}>Transfer History</h2>
          <div style={{ display: 'flex', gap: 8, alignItems: 'center' }}>
            {(
              [
                { key: 'all', label: 'All Transfers' },
                { key: StockMovementType.TransferOut, label: 'Transfer Out' },
                { key: StockMovementType.TransferIn, label: 'Transfer In' }
              ] as const
            ).map((item) => (
              <button
                key={String(item.key)}
                type="button"
                className={`btn${historyFilter === item.key ? ' btn-primary' : ''}`}
                style={{ padding: '5px 10px', fontSize: 13 }}
                onClick={() => {
                  setHistoryFilter(item.key);
                  setHistoryPage(1);
                }}
              >
                {item.label}
              </button>
            ))}
          </div>
        </div>

        {historyQuery.isLoading ? (
          <LoadingState label="Loading transfer history..." />
        ) : historyQuery.isError ? (
          <ErrorState
            message={getErrorMessage(historyQuery.error)}
            onRetry={() => void historyQuery.refetch()}
          />
        ) : !historyData || historyData.items.length === 0 ? (
          <div style={{ padding: '16px 0', color: 'var(--color-text-muted)' }}>
            No transfer movements found.
          </div>
        ) : (
          <>
            <div style={{ overflowX: 'auto' }}>
              <table style={{ width: '100%', borderCollapse: 'collapse', textAlign: 'left' }}>
                <thead>
                  <tr style={{ borderBottom: '1px solid var(--color-border)' }}>
                    <th style={{ padding: '10px 8px' }}>Occurred</th>
                    <th style={{ padding: '10px 8px' }}>Type</th>
                    <th style={{ padding: '10px 8px' }}>Product</th>
                    <th style={{ padding: '10px 8px' }}>Warehouse</th>
                    <th style={{ padding: '10px 8px' }}>Quantity</th>
                    <th style={{ padding: '10px 8px' }}>Reference</th>
                    <th style={{ padding: '10px 8px' }}>Transfer Group</th>
                    <PermissionGate permission="inventory.stock.reverse">
                      <th style={{ padding: '10px 8px' }}>Actions</th>
                    </PermissionGate>
                  </tr>
                </thead>
                <tbody>
                  {historyData.items.map((m) => {
                    const prod = productMap.get(m.productId);
                    const wh = warehouseMap.get(m.warehouseId);
                    const canReverse = Boolean(m.transferGroupId && !m.reversedMovementId);
                    return (
                      <tr
                        key={m.id}
                        style={{ borderBottom: '1px solid var(--color-border)' }}
                      >
                        <td style={{ padding: '10px 8px', color: 'var(--color-text-muted)' }}>
                          {formatDateTime(m.occurredAtUtc)}
                        </td>
                        <td style={{ padding: '10px 8px' }}>
                          <span className="badge">{formatMovementType(m.movementType)}</span>
                        </td>
                        <td style={{ padding: '10px 8px' }}>
                          {prod ? `${prod.sku} — ${prod.name}` : m.productId}
                        </td>
                        <td style={{ padding: '10px 8px' }}>
                          {wh ? `${wh.code} — ${wh.name}` : m.warehouseId}
                        </td>
                        <td style={{ padding: '10px 8px', fontWeight: 500 }}>
                          {formatQuantity(m.quantity, prod?.unitDecimalPrecision ?? 2)}
                        </td>
                        <td style={{ padding: '10px 8px', color: 'var(--color-text-muted)' }}>
                          {m.referenceNumber || '-'}
                        </td>
                        <td
                          style={{
                            padding: '10px 8px',
                            fontFamily: 'var(--font-mono)',
                            fontSize: 12,
                            color: 'var(--color-text-muted)'
                          }}
                        >
                          {m.transferGroupId || '-'}
                        </td>
                        <PermissionGate permission="inventory.stock.reverse">
                          <td style={{ padding: '10px 8px' }}>
                            {canReverse ? (
                              <button
                                type="button"
                                className="btn"
                                style={{ padding: '4px 10px', fontSize: 12 }}
                                onClick={() => openReversePrompt(m)}
                              >
                                Reverse Transfer
                              </button>
                            ) : (
                              <span style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                                {m.reversedMovementId ? 'Reversal' : '-'}
                              </span>
                            )}
                          </td>
                        </PermissionGate>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>

            <div
              style={{
                display: 'flex',
                justifyContent: 'space-between',
                alignItems: 'center',
                marginTop: 16
              }}
            >
              <span style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>
                Page {historyData.page} of {historyTotalPages}
              </span>
              <div style={{ display: 'flex', gap: 8 }}>
                <button
                  type="button"
                  className="btn"
                  disabled={historyPage <= 1}
                  onClick={() => setHistoryPage((p) => Math.max(1, p - 1))}
                >
                  Previous
                </button>
                <button
                  type="button"
                  className="btn"
                  disabled={historyPage >= historyTotalPages}
                  onClick={() => setHistoryPage((p) => p + 1)}
                >
                  Next
                </button>
              </div>
            </div>
          </>
        )}
      </div>
    </div>
  );
}
