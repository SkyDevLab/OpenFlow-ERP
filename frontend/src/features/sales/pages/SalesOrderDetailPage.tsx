import React, { useEffect, useRef, useState } from 'react';
import { useParams } from 'react-router-dom';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { usePermission } from '../../../auth/usePermission';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import { DocumentSummaryHeader } from '../../../components/documents/DocumentSummaryHeader';
import { DocumentTotalsCard } from '../../../components/documents/DocumentTotalsCard';
import {
  DocumentTransitionAction,
  DocumentTransitionBar
} from '../../../components/documents/DocumentTransitionBar';
import { formatCurrency, formatQuantity } from '../../inventory/inventoryFormatters';
import {
  useCancelSalesOrderMutation,
  useConfirmSalesOrderMutation,
  useRecordDeliveryMutation,
  useSalesOrderDetailQuery,
  useSalesWarehouseLocationsQuery,
  useSalesWarehousesQuery
} from '../hooks/useSales';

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

export function SalesOrderDetailPage() {
  const { id } = useParams<{ id: string }>();
  const { hasPermission } = usePermission();
  const canManage = hasPermission('sales.orders.manage');
  const canDeliver = hasPermission('sales.orders.deliver');

  const orderQuery = useSalesOrderDetailQuery(id);
  const warehousesQuery = useSalesWarehousesQuery();

  const [warehouseId, setWarehouseId] = useState('');
  const [storageLocationId, setStorageLocationId] = useState('');
  const [referenceNumber, setReferenceNumber] = useState('');
  const [deliveryNotes, setDeliveryNotes] = useState('');
  const [deliverQuantities, setDeliverQuantities] = useState<Record<string, string>>({});
  const [actionError, setActionError] = useState<string | null>(null);
  const [deliveryError, setDeliveryError] = useState<string | null>(null);
  const [deliverySuccess, setDeliverySuccess] = useState<string | null>(null);

  const locationsQuery = useSalesWarehouseLocationsQuery(warehouseId || undefined);

  const confirmMutation = useConfirmSalesOrderMutation();
  const cancelMutation = useCancelSalesOrderMutation();
  const deliverMutation = useRecordDeliveryMutation(id ?? '');
  const deliveryKeyRef = useRef<string | null>(null);

  useEffect(() => {
    const order = orderQuery.data;
    if (!order) return;

    const initial: Record<string, string> = {};
    for (const line of order.lines) {
      initial[line.id] = line.remainingQuantity > 0 ? String(line.remainingQuantity) : '0';
    }
    setDeliverQuantities(initial);
  }, [orderQuery.data]);

  if (orderQuery.isLoading) {
    return <LoadingState label="Loading sales order..." />;
  }

  if (orderQuery.isError || !orderQuery.data) {
    return (
      <ErrorState
        message={orderQuery.error ? getErrorMessage(orderQuery.error) : 'Sales order not found.'}
        onRetry={() => orderQuery.refetch()}
      />
    );
  }

  const order = orderQuery.data;
  const canRecordDelivery =
    canDeliver && (order.status === 'Confirmed' || order.status === 'PartiallyDelivered');

  const transitionActions: DocumentTransitionAction[] = [];
  if (order.status === 'Draft' && canManage) {
    transitionActions.push({
      label: confirmMutation.isPending ? 'Confirming...' : 'Confirm Order',
      variant: 'primary',
      disabled: confirmMutation.isPending,
      onClick: async () => {
        setActionError(null);
        try {
          await confirmMutation.mutateAsync(order.id);
        } catch (err) {
          setActionError(getErrorMessage(err));
        }
      }
    });
  }
  if ((order.status === 'Draft' || order.status === 'Confirmed') && canManage) {
    transitionActions.push({
      label: cancelMutation.isPending ? 'Cancelling...' : 'Cancel Order',
      disabled: cancelMutation.isPending,
      confirmMessage: `Cancel sales order ${order.orderNumber}?`,
      onClick: async () => {
        setActionError(null);
        try {
          await cancelMutation.mutateAsync(order.id);
        } catch (err) {
          setActionError(getErrorMessage(err));
        }
      }
    });
  }

  const handleDeliverySubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setDeliveryError(null);
    setDeliverySuccess(null);

    if (!warehouseId) {
      setDeliveryError('Please select a warehouse.');
      return;
    }

    const linesToDeliver = order.lines
      .map((line) => ({
        salesOrderLineId: line.id,
        remaining: line.remainingQuantity,
        quantity: Number.parseFloat(deliverQuantities[line.id] ?? '0')
      }))
      .filter((item) => Number.isFinite(item.quantity) && item.quantity > 0);

    if (linesToDeliver.length === 0) {
      setDeliveryError('Enter a delivery quantity greater than zero for at least one line.');
      return;
    }

    const overDelivered = linesToDeliver.find((item) => item.quantity > item.remaining);
    if (overDelivered) {
      setDeliveryError('Delivery quantity cannot exceed the remaining quantity on any line.');
      return;
    }

    deliveryKeyRef.current ??= crypto.randomUUID();

    try {
      await deliverMutation.mutateAsync({
        warehouseId,
        storageLocationId: storageLocationId || null,
        referenceNumber: referenceNumber.trim() || null,
        notes: deliveryNotes.trim() || null,
        idempotencyKey: deliveryKeyRef.current,
        lines: linesToDeliver.map((item) => ({
          salesOrderLineId: item.salesOrderLineId,
          quantity: item.quantity
        }))
      });
      deliveryKeyRef.current = null;
      setReferenceNumber('');
      setDeliveryNotes('');
      setDeliverySuccess('Delivery recorded and inventory stock issued.');
    } catch (err) {
      setDeliveryError(getErrorMessage(err));
    }
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader
        title={`Sales Order ${order.orderNumber}`}
        subtitle={`Customer: ${order.customerName}`}
      />

      <DocumentSummaryHeader
        documentNumber={order.orderNumber}
        status={order.status}
        partyLabel="Customer"
        partyName={order.customerName}
        documentDate={order.orderDate}
        expectedDateLabel="Expected Delivery"
        expectedDate={order.expectedDeliveryDate}
        currencyCode={order.currencyCode}
        backTo="/sales/orders"
        backLabel="Back to Sales Orders"
      />

      {actionError && <div className="alert-error">{actionError}</div>}

      <DocumentTransitionBar actions={transitionActions} />

      <div className="card" style={{ padding: 0, overflowX: 'auto' }}>
        <div style={{ padding: '12px 14px', fontWeight: 600, borderBottom: '1px solid var(--color-border)' }}>
          Order Lines
        </div>
        <table style={{ width: '100%', borderCollapse: 'collapse' }}>
          <thead>
            <tr style={{ borderBottom: '1px solid var(--color-border)', textAlign: 'left' }}>
              <th style={{ padding: '10px 14px' }}>#</th>
              <th style={{ padding: '10px 14px' }}>Product</th>
              <th style={{ padding: '10px 14px', textAlign: 'right' }}>Ordered</th>
              <th style={{ padding: '10px 14px', textAlign: 'right' }}>Delivered</th>
              <th style={{ padding: '10px 14px', textAlign: 'right' }}>Remaining</th>
              <th style={{ padding: '10px 14px', textAlign: 'right' }}>Unit Price</th>
              <th style={{ padding: '10px 14px', textAlign: 'right' }}>Tax %</th>
              <th style={{ padding: '10px 14px', textAlign: 'right' }}>Line Total</th>
            </tr>
          </thead>
          <tbody>
            {order.lines.map((line) => (
              <tr key={line.id} style={{ borderBottom: '1px solid var(--color-border)' }}>
                <td style={{ padding: '10px 14px' }}>{line.lineNumber}</td>
                <td style={{ padding: '10px 14px' }}>
                  <div style={{ fontWeight: 500 }}>{line.productSku} — {line.productName}</div>
                  {line.notes && (
                    <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>{line.notes}</div>
                  )}
                </td>
                <td style={{ padding: '10px 14px', textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                  {formatQuantity(line.quantityOrdered)} {line.unitAbbreviation}
                </td>
                <td style={{ padding: '10px 14px', textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                  {formatQuantity(line.quantityDelivered)}
                </td>
                <td style={{ padding: '10px 14px', textAlign: 'right', fontVariantNumeric: 'tabular-nums', fontWeight: 600 }}>
                  {formatQuantity(line.remainingQuantity)}
                </td>
                <td style={{ padding: '10px 14px', textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                  {formatCurrency(line.unitPrice, order.currencyCode)}
                </td>
                <td style={{ padding: '10px 14px', textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                  {line.taxRatePercent}%
                </td>
                <td style={{ padding: '10px 14px', textAlign: 'right', fontWeight: 600, fontVariantNumeric: 'tabular-nums' }}>
                  {formatCurrency(line.lineTotal, order.currencyCode)}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', gap: 16, flexWrap: 'wrap' }}>
        {order.notes ? (
          <div className="card" style={{ flex: 1, minWidth: 260 }}>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)', marginBottom: 4 }}>Notes</div>
            <div style={{ whiteSpace: 'pre-wrap' }}>{order.notes}</div>
          </div>
        ) : (
          <div />
        )}
        <DocumentTotalsCard
          subtotal={order.subtotal}
          taxTotal={order.taxTotal}
          grandTotal={order.grandTotal}
          currencyCode={order.currencyCode}
        />
      </div>

      {canRecordDelivery && (
        <PermissionGate permission="sales.orders.deliver">
          <form className="card" onSubmit={handleDeliverySubmit} style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
            <div style={{ fontWeight: 600, fontSize: 16 }}>Record Delivery Note</div>
            {deliveryError && <div className="alert-error">{deliveryError}</div>}
            {deliverySuccess && <div className="alert-success">{deliverySuccess}</div>}

            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', gap: 12 }}>
              <div>
                <label style={labelStyle} htmlFor="del-warehouse">Warehouse *</label>
                <select
                  id="del-warehouse"
                  value={warehouseId}
                  onChange={(e) => {
                    setWarehouseId(e.target.value);
                    setStorageLocationId('');
                  }}
                  style={inputStyle}
                >
                  <option value="">Select warehouse...</option>
                  {(warehousesQuery.data?.items ?? []).map((w) => (
                    <option key={w.id} value={w.id}>
                      {w.code} — {w.name}
                    </option>
                  ))}
                </select>
              </div>
              <div>
                <label style={labelStyle} htmlFor="del-location">Storage Location (Optional)</label>
                <select
                  id="del-location"
                  value={storageLocationId}
                  onChange={(e) => setStorageLocationId(e.target.value)}
                  disabled={!warehouseId}
                  style={inputStyle}
                >
                  <option value="">Default / Any Location</option>
                  {(locationsQuery.data?.items ?? []).map((loc) => (
                    <option key={loc.id} value={loc.id}>
                      {loc.code} — {loc.name}
                    </option>
                  ))}
                </select>
              </div>
              <div>
                <label style={labelStyle} htmlFor="del-ref">Reference Number</label>
                <input
                  id="del-ref"
                  type="text"
                  value={referenceNumber}
                  onChange={(e) => setReferenceNumber(e.target.value)}
                  placeholder={order.orderNumber}
                  style={inputStyle}
                />
              </div>
            </div>

            <div>
              <label style={labelStyle} htmlFor="del-notes">Delivery Notes</label>
              <input
                id="del-notes"
                type="text"
                value={deliveryNotes}
                onChange={(e) => setDeliveryNotes(e.target.value)}
                style={inputStyle}
              />
            </div>

            <div style={{ overflowX: 'auto' }}>
              <table style={{ width: '100%', borderCollapse: 'collapse' }}>
                <thead>
                  <tr style={{ borderBottom: '1px solid var(--color-border)', textAlign: 'left' }}>
                    <th style={{ padding: '8px 10px' }}>Product</th>
                    <th style={{ padding: '8px 10px', textAlign: 'right' }}>Remaining</th>
                    <th style={{ padding: '8px 10px', textAlign: 'right', width: 160 }}>Deliver Qty</th>
                  </tr>
                </thead>
                <tbody>
                  {order.lines
                    .filter((l) => l.remainingQuantity > 0)
                    .map((line) => (
                      <tr key={line.id} style={{ borderBottom: '1px solid var(--color-border)' }}>
                        <td style={{ padding: '8px 10px' }}>
                          {line.productSku} — {line.productName}
                        </td>
                        <td style={{ padding: '8px 10px', textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                          {formatQuantity(line.remainingQuantity)} {line.unitAbbreviation}
                        </td>
                        <td style={{ padding: '8px 10px', textAlign: 'right' }}>
                          <input
                            type="number"
                            aria-label={`Deliver quantity for ${line.productSku}`}
                            min="0"
                            max={line.remainingQuantity}
                            step="any"
                            value={deliverQuantities[line.id] ?? '0'}
                            onChange={(e) =>
                              setDeliverQuantities((prev) => ({
                                ...prev,
                                [line.id]: e.target.value
                              }))
                            }
                            style={{ ...inputStyle, textAlign: 'right' }}
                          />
                        </td>
                      </tr>
                    ))}
                </tbody>
              </table>
            </div>

            <div style={{ display: 'flex', justifyContent: 'flex-end' }}>
              <button type="submit" className="btn btn-primary" disabled={deliverMutation.isPending}>
                {deliverMutation.isPending ? 'Recording Delivery...' : 'Record Delivery'}
              </button>
            </div>
          </form>
        </PermissionGate>
      )}

      {order.deliveries.length > 0 && (
        <div className="card" style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
          <div style={{ fontWeight: 600, fontSize: 16 }}>Delivery History</div>
          {order.deliveries.map((del) => (
            <div
              key={del.id}
              style={{
                padding: 12,
                border: '1px solid var(--color-border)',
                borderRadius: 'var(--radius-sm)'
              }}
            >
              <div style={{ display: 'flex', justifyContent: 'space-between', flexWrap: 'wrap', gap: 8, marginBottom: 8 }}>
                <span style={{ fontFamily: 'var(--font-mono)', fontWeight: 600 }}>{del.deliveryNumber}</span>
                <span style={{ color: 'var(--color-text-muted)', fontSize: 13 }}>
                  {new Date(del.deliveredAtUtc).toLocaleString()}
                </span>
              </div>
              <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: 13 }}>
                <thead>
                  <tr style={{ borderBottom: '1px solid var(--color-border)', textAlign: 'left' }}>
                    <th style={{ padding: '6px 8px' }}>Order Line</th>
                    <th style={{ padding: '6px 8px', textAlign: 'right' }}>Qty Delivered</th>
                    <th style={{ padding: '6px 8px', textAlign: 'right' }}>Unit Cost</th>
                    <th style={{ padding: '6px 8px', textAlign: 'right' }}>COGS</th>
                  </tr>
                </thead>
                <tbody>
                  {del.lines.map((dl) => {
                    const orderLine = order.lines.find((l) => l.id === dl.salesOrderLineId);
                    return (
                      <tr key={dl.id} style={{ borderBottom: '1px solid var(--color-border)' }}>
                        <td style={{ padding: '6px 8px' }}>
                          {orderLine ? `${orderLine.productSku} — ${orderLine.productName}` : dl.productId}
                        </td>
                        <td style={{ padding: '6px 8px', textAlign: 'right' }}>{formatQuantity(dl.quantityDelivered)}</td>
                        <td style={{ padding: '6px 8px', textAlign: 'right' }}>
                          {dl.unitCost !== null ? formatCurrency(dl.unitCost, order.currencyCode) : '-'}
                        </td>
                        <td style={{ padding: '6px 8px', textAlign: 'right' }}>
                          {dl.totalCogs !== null ? formatCurrency(dl.totalCogs, order.currencyCode) : '-'}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          ))}
        </div>
      )}
    </div>
  );
}
