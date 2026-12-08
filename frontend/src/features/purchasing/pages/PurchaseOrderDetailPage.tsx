import React, { useEffect, useMemo, useRef, useState } from 'react';
import { useParams } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import {
  EditableDocumentLine,
  computeDocumentTotals
} from '../../../api/businessDocumentTypes';
import { getCatalogProducts } from '../../../api/catalogProductsApi';
import { getLocations, getWarehouses } from '../../../api/inventoryWarehouseApi';
import { normalizePurchaseOrderStatus } from '../../../api/purchasingApi';
import { ApiError } from '../../../api/types';
import { usePermission } from '../../../auth/usePermission';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import { DocumentLineEditor } from '../../../components/documents/DocumentLineEditor';
import { DocumentSummaryHeader } from '../../../components/documents/DocumentSummaryHeader';
import { DocumentTotalsCard } from '../../../components/documents/DocumentTotalsCard';
import {
  DocumentTransitionAction,
  DocumentTransitionBar
} from '../../../components/documents/DocumentTransitionBar';
import { formatCurrency } from '../../inventory/inventoryFormatters';
import {
  useCancelPurchaseOrderMutation,
  usePurchaseOrderQuery,
  useReceivePurchaseOrderMutation,
  useSubmitPurchaseOrderMutation,
  useSuppliersQuery,
  useUpdatePurchaseOrderMutation
} from '../hooks/usePurchasing';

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

export function PurchaseOrderDetailPage() {
  const { id } = useParams<{ id: string }>();
  const { hasPermission } = usePermission();

  const orderQuery = usePurchaseOrderQuery(id);
  const updateMutation = useUpdatePurchaseOrderMutation();
  const submitMutation = useSubmitPurchaseOrderMutation();
  const cancelMutation = useCancelPurchaseOrderMutation();
  const receiveMutation = useReceivePurchaseOrderMutation();
  const receiptKeyRef = useRef<string | null>(null);

  const [editMode, setEditMode] = useState(false);
  const [supplierId, setSupplierId] = useState('');
  const [orderDate, setOrderDate] = useState('');
  const [expectedDate, setExpectedDate] = useState('');
  const [currencyCode, setCurrencyCode] = useState('USD');
  const [referenceNumber, setReferenceNumber] = useState('');
  const [notes, setNotes] = useState('');
  const [editLines, setEditLines] = useState<EditableDocumentLine[]>([]);

  const [receiveOpen, setReceiveOpen] = useState(false);
  const [warehouseId, setWarehouseId] = useState('');
  const [storageLocationId, setStorageLocationId] = useState('');
  const [receiptDate, setReceiptDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [receiptRef, setReceiptRef] = useState('');
  const [receiptNotes, setReceiptNotes] = useState('');
  const [receiveQuantities, setReceiveQuantities] = useState<Record<string, string>>({});

  const [actionError, setActionError] = useState<string | null>(null);
  const [actionSuccess, setActionSuccess] = useState<string | null>(null);

  const suppliersQuery = useSuppliersQuery({ isActive: true, page: 1, pageSize: 200 }, editMode);
  const productsQuery = useQuery({
    queryKey: ['catalog', 'products', 'purchasing-lookup'],
    queryFn: ({ signal }) => getCatalogProducts({ isActive: true, page: 1, pageSize: 200 }, signal),
    enabled: editMode
  });

  const warehousesQuery = useQuery({
    queryKey: ['inventory', 'warehouses', 'purchasing-lookup'],
    queryFn: ({ signal }) => getWarehouses({ isActive: true, page: 1, pageSize: 100 }, signal),
    enabled: receiveOpen
  });

  const locationsQuery = useQuery({
    queryKey: ['inventory', 'locations', warehouseId],
    queryFn: ({ signal }) =>
      getLocations(warehouseId, { isActive: true, page: 1, pageSize: 100 }, signal),
    enabled: receiveOpen && Boolean(warehouseId)
  });

  useEffect(() => {
    const order = orderQuery.data;
    if (!order) return;

    setSupplierId(order.supplierId);
    setOrderDate(order.orderDate);
    setExpectedDate(order.expectedDate ?? '');
    setCurrencyCode(order.currencyCode);
    setReferenceNumber(order.referenceNumber ?? '');
    setNotes(order.notes ?? '');
    setEditLines(
      order.lines.map((l) => ({
        key: l.id,
        productId: l.productId,
        quantity: String(l.orderedQuantity),
        unitPrice: String(l.unitPrice),
        taxRatePercent: String(l.taxRatePercent),
        notes: l.notes ?? ''
      }))
    );

    const defaults: Record<string, string> = {};
    for (const l of order.lines) {
      defaults[l.id] = l.remainingQuantity > 0 ? String(l.remainingQuantity) : '0';
    }
    setReceiveQuantities(defaults);
  }, [orderQuery.data]);

  const editTotals = useMemo(
    () =>
      computeDocumentTotals(
        editLines.map((l) => ({
          quantity: Number(l.quantity) || 0,
          unitPrice: Number(l.unitPrice) || 0,
          taxRatePercent: Number(l.taxRatePercent) || 0
        }))
      ),
    [editLines]
  );

  if (orderQuery.isLoading) {
    return <LoadingState label="Loading purchase order..." />;
  }

  if (orderQuery.isError || !orderQuery.data) {
    return (
      <ErrorState
        message={orderQuery.isError ? getErrorMessage(orderQuery.error) : 'Purchase order not found.'}
        onRetry={() => void orderQuery.refetch()}
      />
    );
  }

  const order = orderQuery.data;
  const statusKey = normalizePurchaseOrderStatus(order.status);
  const isDraft = statusKey === 'draft';
  const canReceive = statusKey === 'submitted' || statusKey === 'partiallyreceived';
  const canCancel = statusKey === 'draft' || statusKey === 'submitted';

  const canManage = hasPermission('purchasing.orders.manage');
  const canSubmitPerm = hasPermission('purchasing.orders.submit');
  const canReceivePerm = hasPermission('purchasing.orders.receive');

  const transitionActions: DocumentTransitionAction[] = [];

  if (isDraft && canManage) {
    transitionActions.push({
      label: editMode ? 'Cancel Edit' : 'Edit Draft',
      onClick: () => {
        setActionError(null);
        setEditMode((v) => !v);
      }
    });
  }

  if (isDraft && canSubmitPerm && !editMode) {
    transitionActions.push({
      label: submitMutation.isPending ? 'Submitting...' : 'Submit Order',
      variant: 'primary',
      disabled: submitMutation.isPending,
      confirmMessage: `Submit purchase order ${order.orderNumber} to ${order.supplierName}?`,
      onClick: () => {
        setActionError(null);
        setActionSuccess(null);
        void submitMutation
          .mutateAsync(order.id)
          .then(() => setActionSuccess('Purchase order submitted.'))
          .catch((err) => setActionError(getErrorMessage(err)));
      }
    });
  }

  if (canReceive && canReceivePerm) {
    transitionActions.push({
      label: receiveOpen ? 'Hide Goods Receipt' : 'Receive Goods',
      variant: 'primary',
      onClick: () => {
        setActionError(null);
        setReceiveOpen((v) => !v);
      }
    });
  }

  if (canCancel && canManage && !editMode) {
    transitionActions.push({
      label: cancelMutation.isPending ? 'Cancelling...' : 'Cancel Order',
      disabled: cancelMutation.isPending,
      confirmMessage: `Are you sure you want to cancel purchase order ${order.orderNumber}?`,
      onClick: () => {
        setActionError(null);
        setActionSuccess(null);
        void cancelMutation
          .mutateAsync(order.id)
          .then(() => setActionSuccess('Purchase order cancelled.'))
          .catch((err) => setActionError(getErrorMessage(err)));
      }
    });
  }

  const handleSaveDraft = async (e: React.FormEvent) => {
    e.preventDefault();
    setActionError(null);
    setActionSuccess(null);

    const parsedLines = editLines
      .filter((l) => l.productId)
      .map((l) => ({
        productId: l.productId,
        orderedQuantity: Number(l.quantity),
        unitPrice: Number(l.unitPrice),
        taxRatePercent: Number(l.taxRatePercent) || 0,
        notes: l.notes.trim() || null
      }));

    if (parsedLines.length === 0) {
      setActionError('Purchase order must contain at least one line.');
      return;
    }

    try {
      await updateMutation.mutateAsync({
        id: order.id,
        req: {
          supplierId,
          orderDate,
          expectedDate: expectedDate || null,
          currencyCode: currencyCode.trim().toUpperCase() || null,
          referenceNumber: referenceNumber.trim() || null,
          notes: notes.trim() || null,
          lines: parsedLines
        }
      });
      setEditMode(false);
      setActionSuccess('Draft purchase order updated.');
    } catch (error) {
      setActionError(getErrorMessage(error));
    }
  };

  const handleReceiveSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setActionError(null);
    setActionSuccess(null);

    if (!warehouseId) {
      setActionError('Please select a receiving warehouse.');
      return;
    }

    const linesToReceive = order.lines
      .map((l) => ({
        purchaseOrderLineId: l.id,
        quantityReceived: Number(receiveQuantities[l.id] || '0')
      }))
      .filter((l) => l.quantityReceived > 0);

    if (linesToReceive.length === 0) {
      setActionError('Enter a positive quantity to receive for at least one line.');
      return;
    }

    receiptKeyRef.current ??= crypto.randomUUID();

    try {
      const receipt = await receiveMutation.mutateAsync({
        id: order.id,
        req: {
          warehouseId,
          storageLocationId: storageLocationId || null,
          receiptDate,
          referenceNumber: receiptRef.trim() || null,
          notes: receiptNotes.trim() || null,
          idempotencyKey: receiptKeyRef.current,
          lines: linesToReceive
        }
      });
      receiptKeyRef.current = null;
      setReceiveOpen(false);
      setReceiptRef('');
      setReceiptNotes('');
      setActionSuccess(`Goods receipt ${receipt.receiptNumber} recorded and inventory updated.`);
    } catch (error) {
      setActionError(getErrorMessage(error));
    }
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader
        title={`Purchase Order ${order.orderNumber}`}
        subtitle={`Supplier: ${order.supplierName}`}
        actions={<DocumentTransitionBar actions={transitionActions} />}
      />

      {actionError && <div className="alert-error">{actionError}</div>}
      {actionSuccess && (
        <div
          className="card"
          style={{
            background: 'var(--color-success-soft)',
            borderColor: '#bbf7d0',
            color: 'var(--color-success)',
            padding: '10px 14px'
          }}
        >
          {actionSuccess}
        </div>
      )}

      <DocumentSummaryHeader
        documentNumber={order.orderNumber}
        status={statusKey}
        partyLabel="Supplier"
        partyName={order.supplierName}
        documentDate={order.orderDate}
        expectedDateLabel="Expected Delivery"
        expectedDate={order.expectedDate}
        currencyCode={order.currencyCode}
        referenceNumber={order.referenceNumber}
        backTo="/purchasing/orders"
        backLabel="Back to Purchase Orders"
      />

      {receiveOpen && canReceive && (
        <form className="card" onSubmit={handleReceiveSubmit} style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
          <div style={{ fontWeight: 600, fontSize: 16 }}>Record Goods Receipt</div>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))', gap: 12 }}>
            <div>
              <label style={labelStyle} htmlFor="grn-warehouse">Warehouse *</label>
              <select
                id="grn-warehouse"
                style={inputStyle}
                value={warehouseId}
                onChange={(e) => {
                  setWarehouseId(e.target.value);
                  setStorageLocationId('');
                }}
                required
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
              <label style={labelStyle} htmlFor="grn-location">Storage Location (Optional)</label>
              <select
                id="grn-location"
                style={inputStyle}
                value={storageLocationId}
                onChange={(e) => setStorageLocationId(e.target.value)}
                disabled={!warehouseId}
              >
                <option value="">Default / Unassigned</option>
                {(locationsQuery.data?.items ?? []).map((loc) => (
                  <option key={loc.id} value={loc.id}>
                    {loc.code} — {loc.name}
                  </option>
                ))}
              </select>
            </div>
            <div>
              <label style={labelStyle} htmlFor="grn-date">Receipt Date *</label>
              <input
                id="grn-date"
                type="date"
                style={inputStyle}
                value={receiptDate}
                onChange={(e) => setReceiptDate(e.target.value)}
                required
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="grn-ref">Packing Slip / Reference</label>
              <input
                id="grn-ref"
                style={inputStyle}
                value={receiptRef}
                onChange={(e) => setReceiptRef(e.target.value)}
              />
            </div>
          </div>

          <div>
            <label style={labelStyle} htmlFor="grn-notes">Notes</label>
            <input
              id="grn-notes"
              style={inputStyle}
              value={receiptNotes}
              onChange={(e) => setReceiptNotes(e.target.value)}
            />
          </div>

          <table style={{ width: '100%', borderCollapse: 'collapse' }}>
            <thead>
              <tr style={{ borderBottom: '1px solid var(--color-border)', textAlign: 'left' }}>
                <th style={{ padding: '8px 10px' }}>Product</th>
                <th style={{ padding: '8px 10px', textAlign: 'right' }}>Ordered</th>
                <th style={{ padding: '8px 10px', textAlign: 'right' }}>Already Received</th>
                <th style={{ padding: '8px 10px', textAlign: 'right' }}>Remaining</th>
                <th style={{ padding: '8px 10px', textAlign: 'right', width: 150 }}>Qty to Receive</th>
              </tr>
            </thead>
            <tbody>
              {order.lines.map((line) => (
                <tr key={line.id} style={{ borderBottom: '1px solid var(--color-border)' }}>
                  <td style={{ padding: '8px 10px' }}>
                    <span style={{ fontFamily: 'var(--font-mono)', marginRight: 6 }}>{line.productSku}</span>
                    {line.productName} ({line.unitAbbreviation})
                  </td>
                  <td style={{ padding: '8px 10px', textAlign: 'right' }}>{line.orderedQuantity}</td>
                  <td style={{ padding: '8px 10px', textAlign: 'right' }}>{line.receivedQuantity}</td>
                  <td style={{ padding: '8px 10px', textAlign: 'right' }}>{line.remainingQuantity}</td>
                  <td style={{ padding: '8px 10px', textAlign: 'right' }}>
                    <input
                      type="number"
                      min={0}
                      max={line.remainingQuantity}
                      step="any"
                      disabled={line.remainingQuantity <= 0}
                      style={{ ...inputStyle, textAlign: 'right' }}
                      value={receiveQuantities[line.id] ?? '0'}
                      onChange={(e) =>
                        setReceiveQuantities((prev) => ({ ...prev, [line.id]: e.target.value }))
                      }
                    />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>

          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
            <button type="button" className="btn" onClick={() => setReceiveOpen(false)}>
              Cancel
            </button>
            <button type="submit" className="btn btn-primary" disabled={receiveMutation.isPending}>
              {receiveMutation.isPending ? 'Posting Receipt...' : 'Post Goods Receipt'}
            </button>
          </div>
        </form>
      )}

      {editMode && isDraft ? (
        <form className="card" onSubmit={handleSaveDraft} style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))', gap: 12 }}>
            <div>
              <label style={labelStyle} htmlFor="edit-supplier">Supplier *</label>
              <select
                id="edit-supplier"
                style={inputStyle}
                value={supplierId}
                onChange={(e) => setSupplierId(e.target.value)}
                required
              >
                {(suppliersQuery.data?.items ?? []).map((sup) => (
                  <option key={sup.id} value={sup.id}>
                    {sup.code} — {sup.name}
                  </option>
                ))}
              </select>
            </div>
            <div>
              <label style={labelStyle} htmlFor="edit-order-date">Order Date *</label>
              <input
                id="edit-order-date"
                type="date"
                style={inputStyle}
                value={orderDate}
                onChange={(e) => setOrderDate(e.target.value)}
                required
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="edit-expected-date">Expected Delivery</label>
              <input
                id="edit-expected-date"
                type="date"
                style={inputStyle}
                value={expectedDate}
                onChange={(e) => setExpectedDate(e.target.value)}
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="edit-currency">Currency</label>
              <input
                id="edit-currency"
                maxLength={3}
                style={inputStyle}
                value={currencyCode}
                onChange={(e) => setCurrencyCode(e.target.value.toUpperCase())}
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="edit-ref">Reference Number</label>
              <input
                id="edit-ref"
                style={inputStyle}
                value={referenceNumber}
                onChange={(e) => setReferenceNumber(e.target.value)}
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="edit-notes">Notes</label>
              <input
                id="edit-notes"
                style={inputStyle}
                value={notes}
                onChange={(e) => setNotes(e.target.value)}
              />
            </div>
          </div>

          <DocumentLineEditor
            lines={editLines}
            products={productsQuery.data?.items ?? []}
            priceLabel="Unit Cost"
            onChange={setEditLines}
          />

          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-end', flexWrap: 'wrap', gap: 16 }}>
            <div style={{ display: 'flex', gap: 8 }}>
              <button type="button" className="btn" onClick={() => setEditMode(false)}>
                Cancel
              </button>
              <button type="submit" className="btn btn-primary" disabled={updateMutation.isPending}>
                {updateMutation.isPending ? 'Saving...' : 'Save Draft'}
              </button>
            </div>
            <DocumentTotalsCard
              subtotal={editTotals.subtotal}
              taxTotal={editTotals.taxTotal}
              grandTotal={editTotals.grandTotal}
              currencyCode={currencyCode}
            />
          </div>
        </form>
      ) : (
        <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
          <div className="card" style={{ padding: 0, overflowX: 'auto' }}>
            <table style={{ width: '100%', borderCollapse: 'collapse' }}>
              <thead>
                <tr style={{ borderBottom: '1px solid var(--color-border)', textAlign: 'left' }}>
                  <th style={{ padding: '10px 14px' }}>#</th>
                  <th style={{ padding: '10px 14px' }}>Product</th>
                  <th style={{ padding: '10px 14px', textAlign: 'right' }}>Ordered</th>
                  <th style={{ padding: '10px 14px', textAlign: 'right' }}>Received</th>
                  <th style={{ padding: '10px 14px', textAlign: 'right' }}>Remaining</th>
                  <th style={{ padding: '10px 14px', textAlign: 'right' }}>Unit Cost</th>
                  <th style={{ padding: '10px 14px', textAlign: 'right' }}>Tax %</th>
                  <th style={{ padding: '10px 14px', textAlign: 'right' }}>Line Total</th>
                </tr>
              </thead>
              <tbody>
                {order.lines.map((line) => (
                  <tr key={line.id} style={{ borderBottom: '1px solid var(--color-border)' }}>
                    <td style={{ padding: '10px 14px', color: 'var(--color-text-muted)' }}>{line.lineNumber}</td>
                    <td style={{ padding: '10px 14px' }}>
                      <div style={{ fontWeight: 500 }}>{line.productName}</div>
                      <div style={{ fontSize: 12, color: 'var(--color-text-muted)', fontFamily: 'var(--font-mono)' }}>
                        {line.productSku} · {line.unitAbbreviation}
                      </div>
                    </td>
                    <td style={{ padding: '10px 14px', textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                      {line.orderedQuantity}
                    </td>
                    <td style={{ padding: '10px 14px', textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                      {line.receivedQuantity}
                    </td>
                    <td style={{ padding: '10px 14px', textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                      {line.remainingQuantity}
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

          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', flexWrap: 'wrap', gap: 16 }}>
            <div className="card" style={{ flex: '1 1 300px' }}>
              <div style={{ fontSize: 12, color: 'var(--color-text-muted)', marginBottom: 4 }}>Notes</div>
              <div>{order.notes || 'No notes.'}</div>
            </div>
            <DocumentTotalsCard
              subtotal={order.subtotal}
              taxTotal={order.taxTotal}
              grandTotal={order.grandTotal}
              currencyCode={order.currencyCode}
            />
          </div>
        </div>
      )}

      <div className="card" style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
        <h2 style={{ margin: 0, fontSize: 16 }}>Goods Receipts & Inventory Impact</h2>
        {order.receipts.length === 0 ? (
          <div style={{ color: 'var(--color-text-muted)' }}>No goods receipts recorded yet.</div>
        ) : (
          <div style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
            {order.receipts.map((receipt) => (
              <div
                key={receipt.id}
                style={{
                  border: '1px solid var(--color-border)',
                  borderRadius: 'var(--radius-sm)',
                  padding: 12
                }}
              >
                <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 8, flexWrap: 'wrap', gap: 8 }}>
                  <span style={{ fontWeight: 600, fontFamily: 'var(--font-mono)' }}>
                    {receipt.receiptNumber}
                  </span>
                  <span style={{ color: 'var(--color-text-muted)', fontSize: 13 }}>
                    Receipt Date: {receipt.receiptDate} · Posted: {new Date(receipt.receivedAtUtc).toLocaleString()}
                  </span>
                </div>
                <table style={{ width: '100%', borderCollapse: 'collapse' }}>
                  <thead>
                    <tr style={{ borderBottom: '1px solid var(--color-border)', textAlign: 'left', fontSize: 12 }}>
                      <th style={{ padding: '6px 8px' }}>Product</th>
                      <th style={{ padding: '6px 8px', textAlign: 'right' }}>Qty Received</th>
                      <th style={{ padding: '6px 8px', textAlign: 'right' }}>Unit Cost</th>
                      <th style={{ padding: '6px 8px', textAlign: 'right' }}>New Balance</th>
                      <th style={{ padding: '6px 8px', textAlign: 'right' }}>Valuation Impact</th>
                    </tr>
                  </thead>
                  <tbody>
                    {receipt.lines.map((rl) => (
                      <tr key={rl.id} style={{ borderBottom: '1px solid var(--color-border)' }}>
                        <td style={{ padding: '6px 8px' }}>
                          <span style={{ fontFamily: 'var(--font-mono)', marginRight: 6 }}>{rl.productSku}</span>
                          {rl.productName}
                        </td>
                        <td style={{ padding: '6px 8px', textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                          {rl.quantityReceived} {rl.unitAbbreviation}
                        </td>
                        <td style={{ padding: '6px 8px', textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                          {formatCurrency(rl.unitCost, order.currencyCode)}
                        </td>
                        <td style={{ padding: '6px 8px', textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                          {rl.balanceOnHand ?? '—'}
                        </td>
                        <td style={{ padding: '6px 8px', textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                          {rl.totalValueChange !== null
                            ? formatCurrency(rl.totalValueChange, order.currencyCode)
                            : '—'}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            ))}
          </div>
        )}
      </div>
    </div>
  );
}
