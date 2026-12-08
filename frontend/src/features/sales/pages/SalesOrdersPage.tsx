import React, { useMemo, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import {
  EditableDocumentLine,
  computeDocumentTotals
} from '../../../api/businessDocumentTypes';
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
  useCreateSalesOrderMutation,
  useCustomersQuery,
  useSalesOrdersQuery,
  useSalesProductsQuery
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

function todayIso(): string {
  return new Date().toISOString().slice(0, 10);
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

export function SalesOrdersPage() {
  const navigate = useNavigate();

  const [statusFilter, setStatusFilter] = useState<string>('');
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const pageSize = 20;

  const [showCreateForm, setShowCreateForm] = useState(false);
  const [customerId, setCustomerId] = useState('');
  const [orderDate, setOrderDate] = useState(todayIso);
  const [expectedDeliveryDate, setExpectedDeliveryDate] = useState('');
  const [notes, setNotes] = useState('');
  const [lines, setLines] = useState<EditableDocumentLine[]>([createEmptyLine()]);
  const [formError, setFormError] = useState<string | null>(null);

  const ordersQuery = useSalesOrdersQuery({
    status: statusFilter || undefined,
    search: search.trim() || undefined,
    page,
    pageSize
  });
  const customersQuery = useCustomersQuery({ isActive: true, page: 1, pageSize: 200 });
  const productsQuery = useSalesProductsQuery();
  const createMutation = useCreateSalesOrderMutation();

  const computedTotals = useMemo(
    () =>
      computeDocumentTotals(
        lines.map((l) => ({
          quantity: Number.parseFloat(l.quantity) || 0,
          unitPrice: Number.parseFloat(l.unitPrice) || 0,
          taxRatePercent: Number.parseFloat(l.taxRatePercent) || 0
        }))
      ),
    [lines]
  );

  const resetForm = () => {
    setCustomerId('');
    setOrderDate(todayIso());
    setExpectedDeliveryDate('');
    setNotes('');
    setLines([createEmptyLine()]);
    setFormError(null);
  };

  const handleCreateSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setFormError(null);

    if (!customerId) {
      setFormError('Please select a customer.');
      return;
    }

    const parsedLines = lines
      .filter((l) => l.productId)
      .map((l) => ({
        productId: l.productId,
        quantity: Number.parseFloat(l.quantity),
        unitPrice: Number.parseFloat(l.unitPrice),
        taxRatePercent: Number.parseFloat(l.taxRatePercent) || 0,
        notes: l.notes.trim() || null
      }));

    if (parsedLines.length === 0) {
      setFormError('Please add at least one line with a selected product.');
      return;
    }

    if (parsedLines.some((l) => !Number.isFinite(l.quantity) || l.quantity <= 0)) {
      setFormError('Every line must have a quantity greater than zero.');
      return;
    }

    if (parsedLines.some((l) => !Number.isFinite(l.unitPrice) || l.unitPrice < 0)) {
      setFormError('Unit price cannot be negative.');
      return;
    }

    try {
      const created = await createMutation.mutateAsync({
        customerId,
        orderDate,
        expectedDeliveryDate: expectedDeliveryDate || null,
        currencyCode: null,
        notes: notes.trim() || null,
        lines: parsedLines
      });
      resetForm();
      setShowCreateForm(false);
      navigate(`/sales/orders/${created.id}`);
    } catch (err) {
      setFormError(getErrorMessage(err));
    }
  };

  const totalCount = ordersQuery.data?.totalCount ?? 0;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader
        title="Sales Orders"
        subtitle="Track confirmed customer orders, deliveries, and fulfillment status."
        actions={
          <PermissionGate permission="sales.orders.manage">
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => {
                setShowCreateForm((prev) => !prev);
                setFormError(null);
              }}
            >
              {showCreateForm ? 'Close Form' : '+ New Sales Order'}
            </button>
          </PermissionGate>
        }
      />

      {showCreateForm && (
        <PermissionGate permission="sales.orders.manage">
          <form className="card" onSubmit={handleCreateSubmit} style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
            <div style={{ fontWeight: 600, fontSize: 16 }}>New Sales Order</div>
            {formError && <div className="alert-error">{formError}</div>}

            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', gap: 12 }}>
              <div>
                <label style={labelStyle} htmlFor="so-customer">Customer *</label>
                <select
                  id="so-customer"
                  value={customerId}
                  onChange={(e) => setCustomerId(e.target.value)}
                  style={inputStyle}
                >
                  <option value="">Select customer...</option>
                  {(customersQuery.data?.items ?? []).map((c) => (
                    <option key={c.id} value={c.id}>
                      {c.code} — {c.name}
                    </option>
                  ))}
                </select>
              </div>
              <div>
                <label style={labelStyle} htmlFor="so-date">Order Date *</label>
                <input
                  id="so-date"
                  type="date"
                  value={orderDate}
                  onChange={(e) => setOrderDate(e.target.value)}
                  style={inputStyle}
                />
              </div>
              <div>
                <label style={labelStyle} htmlFor="so-expected">Expected Delivery Date</label>
                <input
                  id="so-expected"
                  type="date"
                  value={expectedDeliveryDate}
                  onChange={(e) => setExpectedDeliveryDate(e.target.value)}
                  style={inputStyle}
                />
              </div>
            </div>

            <DocumentLineEditor
              lines={lines}
              products={productsQuery.data?.items ?? []}
              priceLabel="Unit Price"
              onChange={setLines}
            />

            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', gap: 16, flexWrap: 'wrap' }}>
              <div style={{ flex: 1, minWidth: 240 }}>
                <label style={labelStyle} htmlFor="so-notes">Notes</label>
                <textarea
                  id="so-notes"
                  rows={3}
                  value={notes}
                  onChange={(e) => setNotes(e.target.value)}
                  style={inputStyle}
                />
              </div>
              <DocumentTotalsCard
                subtotal={computedTotals.subtotal}
                taxTotal={computedTotals.taxTotal}
                grandTotal={computedTotals.grandTotal}
              />
            </div>

            <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
              <button
                type="button"
                className="btn"
                onClick={() => {
                  resetForm();
                  setShowCreateForm(false);
                }}
              >
                Cancel
              </button>
              <button type="submit" className="btn btn-primary" disabled={createMutation.isPending}>
                {createMutation.isPending ? 'Creating...' : 'Create Sales Order'}
              </button>
            </div>
          </form>
        </PermissionGate>
      )}

      <div className="card" style={{ display: 'flex', gap: 12, alignItems: 'center', flexWrap: 'wrap' }}>
        <input
          type="search"
          aria-label="Search sales orders"
          placeholder="Search order # or customer..."
          value={search}
          onChange={(e) => {
            setSearch(e.target.value);
            setPage(1);
          }}
          style={{ ...inputStyle, maxWidth: 300 }}
        />

        <select
          aria-label="Filter by status"
          value={statusFilter}
          onChange={(e) => {
            setStatusFilter(e.target.value);
            setPage(1);
          }}
          style={{ ...inputStyle, maxWidth: 200 }}
        >
          <option value="">All Statuses</option>
          <option value="Draft">Draft</option>
          <option value="Confirmed">Confirmed</option>
          <option value="PartiallyDelivered">Partially Delivered</option>
          <option value="Delivered">Delivered</option>
          <option value="Cancelled">Cancelled</option>
        </select>
      </div>

      {ordersQuery.isLoading ? (
        <LoadingState label="Loading sales orders..." />
      ) : ordersQuery.isError ? (
        <ErrorState
          message={getErrorMessage(ordersQuery.error)}
          onRetry={() => ordersQuery.refetch()}
        />
      ) : (ordersQuery.data?.items.length ?? 0) === 0 ? (
        <EmptyState
          title="No sales orders found"
          description="Create a sales order directly or convert a sent quotation."
        />
      ) : (
        <div className="card" style={{ padding: 0, overflowX: 'auto' }}>
          <table style={{ width: '100%', borderCollapse: 'collapse' }}>
            <thead>
              <tr style={{ borderBottom: '1px solid var(--color-border)', textAlign: 'left' }}>
                <th style={{ padding: '10px 14px' }}>Order #</th>
                <th style={{ padding: '10px 14px' }}>Customer</th>
                <th style={{ padding: '10px 14px' }}>Order Date</th>
                <th style={{ padding: '10px 14px' }}>Expected Delivery</th>
                <th style={{ padding: '10px 14px' }}>Status</th>
                <th style={{ padding: '10px 14px', textAlign: 'right' }}>Total</th>
                <th style={{ padding: '10px 14px', textAlign: 'right' }}>Actions</th>
              </tr>
            </thead>
            <tbody>
              {ordersQuery.data!.items.map((o) => (
                <tr key={o.id} style={{ borderBottom: '1px solid var(--color-border)' }}>
                  <td style={{ padding: '10px 14px', fontFamily: 'var(--font-mono)', fontWeight: 600 }}>
                    <Link to={`/sales/orders/${o.id}`}>{o.orderNumber}</Link>
                  </td>
                  <td style={{ padding: '10px 14px' }}>{o.customerName}</td>
                  <td style={{ padding: '10px 14px' }}>{o.orderDate}</td>
                  <td style={{ padding: '10px 14px' }}>{o.expectedDeliveryDate || '-'}</td>
                  <td style={{ padding: '10px 14px' }}>
                    <DocumentStatusBadge status={o.status} />
                  </td>
                  <td style={{ padding: '10px 14px', textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                    {formatCurrency(o.grandTotal, o.currencyCode)}
                  </td>
                  <td style={{ padding: '10px 14px', textAlign: 'right' }}>
                    <Link to={`/sales/orders/${o.id}`} className="btn">
                      Open
                    </Link>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>

          {totalPages > 1 && (
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', padding: '10px 14px' }}>
              <span style={{ color: 'var(--color-text-muted)', fontSize: 13 }}>
                Page {page} of {totalPages} ({totalCount} total)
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
          )}
        </div>
      )}
    </div>
  );
}
