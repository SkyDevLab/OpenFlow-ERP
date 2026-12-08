import React, { useMemo, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import {
  EditableDocumentLine,
  computeDocumentTotals
} from '../../../api/businessDocumentTypes';
import { getCatalogProducts } from '../../../api/catalogProductsApi';
import {
  PurchaseOrderStatus,
  normalizePurchaseOrderStatus
} from '../../../api/purchasingApi';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { EmptyState } from '../../../components/EmptyState';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import { DocumentLineEditor } from '../../../components/documents/DocumentLineEditor';
import { DocumentStatusBadge } from '../../../components/documents/DocumentStatusBadge';
import { DocumentTotalsCard } from '../../../components/documents/DocumentTotalsCard';
import { formatCurrency } from '../../inventory/inventoryFormatters';
import {
  useCreatePurchaseOrderMutation,
  usePurchaseOrdersQuery,
  useSuppliersQuery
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

function createEmptyLine(): EditableDocumentLine {
  return {
    key: `line-${Date.now()}-${Math.random().toString(36).slice(2, 8)}`,
    productId: '',
    quantity: '1',
    unitPrice: '0',
    taxRatePercent: '0',
    notes: ''
  };
}

export function PurchaseOrdersPage() {
  const navigate = useNavigate();
  const [searchInput, setSearchInput] = useState('');
  const [appliedSearch, setAppliedSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState<PurchaseOrderStatus | undefined>(undefined);
  const [page, setPage] = useState(1);
  const pageSize = 20;

  const [createOpen, setCreateOpen] = useState(false);
  const [supplierId, setSupplierId] = useState('');
  const [orderDate, setOrderDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [expectedDate, setExpectedDate] = useState('');
  const [currencyCode, setCurrencyCode] = useState('');
  const [referenceNumber, setReferenceNumber] = useState('');
  const [notes, setNotes] = useState('');
  const [lines, setLines] = useState<EditableDocumentLine[]>([createEmptyLine()]);
  const [formError, setFormError] = useState<string | null>(null);

  const ordersQuery = usePurchaseOrdersQuery({
    search: appliedSearch || undefined,
    status: statusFilter,
    page,
    pageSize
  });

  const suppliersQuery = useSuppliersQuery({ isActive: true, page: 1, pageSize: 200 }, createOpen);
  const productsQuery = useQuery({
    queryKey: ['catalog', 'products', 'purchasing-lookup'],
    queryFn: ({ signal }) => getCatalogProducts({ isActive: true, page: 1, pageSize: 200 }, signal),
    enabled: createOpen
  });

  const createMutation = useCreatePurchaseOrderMutation();

  const selectedSupplier = useMemo(
    () => (suppliersQuery.data?.items ?? []).find((s) => s.id === supplierId),
    [suppliersQuery.data?.items, supplierId]
  );

  const effectiveCurrency = currencyCode.trim().toUpperCase() || selectedSupplier?.currencyCode || 'USD';

  const liveTotals = useMemo(
    () =>
      computeDocumentTotals(
        lines.map((l) => ({
          quantity: Number(l.quantity) || 0,
          unitPrice: Number(l.unitPrice) || 0,
          taxRatePercent: Number(l.taxRatePercent) || 0
        }))
      ),
    [lines]
  );

  const handleSearchSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    setAppliedSearch(searchInput);
    setPage(1);
  };

  const handleCreateSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setFormError(null);

    if (!supplierId) {
      setFormError('Please select a supplier.');
      return;
    }

    const parsedLines = lines
      .filter((l) => l.productId)
      .map((l) => ({
        productId: l.productId,
        orderedQuantity: Number(l.quantity),
        unitPrice: Number(l.unitPrice),
        taxRatePercent: Number(l.taxRatePercent) || 0,
        notes: l.notes.trim() || null
      }));

    if (parsedLines.length === 0) {
      setFormError('Add at least one line with a selected product.');
      return;
    }

    if (parsedLines.some((l) => !Number.isFinite(l.orderedQuantity) || l.orderedQuantity <= 0)) {
      setFormError('All line quantities must be greater than zero.');
      return;
    }

    try {
      const created = await createMutation.mutateAsync({
        supplierId,
        orderDate,
        expectedDate: expectedDate || null,
        currencyCode: currencyCode.trim().toUpperCase() || null,
        referenceNumber: referenceNumber.trim() || null,
        notes: notes.trim() || null,
        lines: parsedLines
      });
      navigate(`/purchasing/orders/${created.id}`);
    } catch (error) {
      setFormError(getErrorMessage(error));
    }
  };

  const totalCount = ordersQuery.data?.totalCount ?? 0;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader
        title="Purchase Orders"
        subtitle="Create, submit, and receive supplier purchase orders."
        actions={
          <PermissionGate permission="purchasing.orders.manage">
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => setCreateOpen((v) => !v)}
            >
              {createOpen ? 'Close Form' : 'New Purchase Order'}
            </button>
          </PermissionGate>
        }
      />

      {createOpen && (
        <form className="card" onSubmit={handleCreateSubmit} style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
          <div style={{ fontWeight: 600, fontSize: 16 }}>Create Draft Purchase Order</div>
          {formError && <div className="alert-error">{formError}</div>}

          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))', gap: 12 }}>
            <div>
              <label style={labelStyle} htmlFor="po-supplier">Supplier *</label>
              <select
                id="po-supplier"
                style={inputStyle}
                value={supplierId}
                onChange={(e) => {
                  const id = e.target.value;
                  setSupplierId(id);
                  const sup = (suppliersQuery.data?.items ?? []).find((s) => s.id === id);
                  if (sup && !currencyCode) {
                    setCurrencyCode(sup.currencyCode);
                  }
                }}
                required
              >
                <option value="">Select supplier...</option>
                {(suppliersQuery.data?.items ?? []).map((sup) => (
                  <option key={sup.id} value={sup.id}>
                    {sup.code} — {sup.name}
                  </option>
                ))}
              </select>
            </div>
            <div>
              <label style={labelStyle} htmlFor="po-order-date">Order Date *</label>
              <input
                id="po-order-date"
                type="date"
                style={inputStyle}
                value={orderDate}
                onChange={(e) => setOrderDate(e.target.value)}
                required
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="po-expected-date">Expected Delivery Date</label>
              <input
                id="po-expected-date"
                type="date"
                style={inputStyle}
                value={expectedDate}
                onChange={(e) => setExpectedDate(e.target.value)}
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="po-currency">Currency</label>
              <input
                id="po-currency"
                maxLength={3}
                style={inputStyle}
                value={currencyCode}
                placeholder={selectedSupplier?.currencyCode ?? 'USD'}
                onChange={(e) => setCurrencyCode(e.target.value.toUpperCase())}
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="po-ref">Reference Number</label>
              <input
                id="po-ref"
                style={inputStyle}
                value={referenceNumber}
                onChange={(e) => setReferenceNumber(e.target.value)}
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="po-notes">Notes</label>
              <input
                id="po-notes"
                style={inputStyle}
                value={notes}
                onChange={(e) => setNotes(e.target.value)}
              />
            </div>
          </div>

          <DocumentLineEditor
            lines={lines}
            products={productsQuery.data?.items ?? []}
            priceLabel="Unit Cost"
            onChange={setLines}
          />

          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-end', flexWrap: 'wrap', gap: 16 }}>
            <div style={{ display: 'flex', gap: 8 }}>
              <button
                type="button"
                className="btn"
                onClick={() => setCreateOpen(false)}
                disabled={createMutation.isPending}
              >
                Cancel
              </button>
              <button
                type="submit"
                className="btn btn-primary"
                disabled={createMutation.isPending}
              >
                {createMutation.isPending ? 'Creating...' : 'Create Draft Order'}
              </button>
            </div>
            <DocumentTotalsCard
              subtotal={liveTotals.subtotal}
              taxTotal={liveTotals.taxTotal}
              grandTotal={liveTotals.grandTotal}
              currencyCode={effectiveCurrency}
            />
          </div>
        </form>
      )}

      <div className="card" style={{ display: 'flex', gap: 12, flexWrap: 'wrap', alignItems: 'center' }}>
        <form onSubmit={handleSearchSubmit} style={{ display: 'flex', gap: 8, flex: '1 1 260px' }}>
          <input
            style={inputStyle}
            value={searchInput}
            onChange={(e) => setSearchInput(e.target.value)}
            placeholder="Search by PO #, supplier, or reference..."
          />
          <button type="submit" className="btn">Search</button>
        </form>
        <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
          {(
            [
              { label: 'All', value: undefined },
              { label: 'Draft', value: PurchaseOrderStatus.Draft },
              { label: 'Submitted', value: PurchaseOrderStatus.Submitted },
              { label: 'Partial', value: PurchaseOrderStatus.PartiallyReceived },
              { label: 'Received', value: PurchaseOrderStatus.Received },
              { label: 'Cancelled', value: PurchaseOrderStatus.Cancelled }
            ] as const
          ).map((opt) => (
            <button
              key={opt.label}
              type="button"
              className={statusFilter === opt.value ? 'btn btn-primary' : 'btn'}
              onClick={() => {
                setStatusFilter(opt.value);
                setPage(1);
              }}
            >
              {opt.label}
            </button>
          ))}
        </div>
      </div>

      {ordersQuery.isLoading ? (
        <LoadingState label="Loading purchase orders..." />
      ) : ordersQuery.isError ? (
        <ErrorState
          message={getErrorMessage(ordersQuery.error)}
          onRetry={() => void ordersQuery.refetch()}
        />
      ) : (ordersQuery.data?.items.length ?? 0) === 0 ? (
        <EmptyState
          title="No purchase orders found"
          description="Create a new purchase order or adjust your filters."
        />
      ) : (
        <div className="card" style={{ padding: 0, overflowX: 'auto' }}>
          <table style={{ width: '100%', borderCollapse: 'collapse' }}>
            <thead>
              <tr style={{ borderBottom: '1px solid var(--color-border)', textAlign: 'left' }}>
                <th style={{ padding: '10px 14px' }}>Order #</th>
                <th style={{ padding: '10px 14px' }}>Supplier</th>
                <th style={{ padding: '10px 14px' }}>Order Date</th>
                <th style={{ padding: '10px 14px' }}>Expected</th>
                <th style={{ padding: '10px 14px' }}>Lines</th>
                <th style={{ padding: '10px 14px' }}>Status</th>
                <th style={{ padding: '10px 14px', textAlign: 'right' }}>Total</th>
              </tr>
            </thead>
            <tbody>
              {ordersQuery.data!.items.map((po) => (
                <tr key={po.id} style={{ borderBottom: '1px solid var(--color-border)' }}>
                  <td style={{ padding: '10px 14px', fontFamily: 'var(--font-mono)', fontWeight: 600 }}>
                    <Link to={`/purchasing/orders/${po.id}`}>{po.orderNumber}</Link>
                  </td>
                  <td style={{ padding: '10px 14px' }}>
                    <Link to={`/purchasing/suppliers/${po.supplierId}`}>{po.supplierName}</Link>
                  </td>
                  <td style={{ padding: '10px 14px' }}>{po.orderDate}</td>
                  <td style={{ padding: '10px 14px', color: 'var(--color-text-muted)' }}>
                    {po.expectedDate || '—'}
                  </td>
                  <td style={{ padding: '10px 14px' }}>{po.lineCount}</td>
                  <td style={{ padding: '10px 14px' }}>
                    <DocumentStatusBadge status={normalizePurchaseOrderStatus(po.status)} />
                  </td>
                  <td style={{ padding: '10px 14px', textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                    {formatCurrency(po.grandTotal, po.currencyCode)}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>

          {totalPages > 1 && (
            <div
              style={{
                display: 'flex',
                justifyContent: 'space-between',
                alignItems: 'center',
                padding: '10px 14px'
              }}
            >
              <span style={{ color: 'var(--color-text-muted)', fontSize: 13 }}>
                Page {page} of {totalPages} ({totalCount} orders)
              </span>
              <div style={{ display: 'flex', gap: 6 }}>
                <button
                  type="button"
                  className="btn"
                  disabled={page <= 1}
                  onClick={() => setPage((p) => p - 1)}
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
          )}
        </div>
      )}
    </div>
  );
}
