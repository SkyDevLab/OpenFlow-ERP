import React, { useMemo, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import {
  EditableDocumentLine,
  computeDocumentTotals
} from '../../../api/businessDocumentTypes';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { usePermission } from '../../../auth/usePermission';
import { EmptyState } from '../../../components/EmptyState';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import { DocumentLineEditor } from '../../../components/documents/DocumentLineEditor';
import { DocumentStatusBadge } from '../../../components/documents/DocumentStatusBadge';
import { DocumentSummaryHeader } from '../../../components/documents/DocumentSummaryHeader';
import { DocumentTotalsCard } from '../../../components/documents/DocumentTotalsCard';
import {
  DocumentTransitionAction,
  DocumentTransitionBar
} from '../../../components/documents/DocumentTransitionBar';
import { formatCurrency } from '../../inventory/inventoryFormatters';
import {
  useCancelQuotationMutation,
  useConvertQuotationMutation,
  useCreateQuotationMutation,
  useCustomersQuery,
  useQuotationDetailQuery,
  useQuotationsQuery,
  useSalesProductsQuery,
  useSendQuotationMutation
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

export function QuotationsPage() {
  const navigate = useNavigate();
  const { hasPermission } = usePermission();
  const canManage = hasPermission('sales.quotations.manage');
  const canConvert = hasPermission('sales.quotations.convert');

  const [statusFilter, setStatusFilter] = useState<string>('');
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const pageSize = 20;

  const [selectedQuotationId, setSelectedQuotationId] = useState<string | null>(null);
  const [showCreateForm, setShowCreateForm] = useState(false);

  const [customerId, setCustomerId] = useState('');
  const [quotationDate, setQuotationDate] = useState(todayIso);
  const [validUntil, setValidUntil] = useState('');
  const [notes, setNotes] = useState('');
  const [lines, setLines] = useState<EditableDocumentLine[]>([createEmptyLine()]);
  const [formError, setFormError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  const quotationsQuery = useQuotationsQuery({
    status: statusFilter || undefined,
    search: search.trim() || undefined,
    page,
    pageSize
  });
  const detailQuery = useQuotationDetailQuery(selectedQuotationId ?? undefined);
  const customersQuery = useCustomersQuery({ isActive: true, page: 1, pageSize: 200 });
  const productsQuery = useSalesProductsQuery();

  const createMutation = useCreateQuotationMutation();
  const sendMutation = useSendQuotationMutation();
  const cancelMutation = useCancelQuotationMutation();
  const convertMutation = useConvertQuotationMutation();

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
    setQuotationDate(todayIso());
    setValidUntil('');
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
        quotationDate,
        validUntil: validUntil || null,
        currencyCode: null,
        notes: notes.trim() || null,
        lines: parsedLines
      });
      resetForm();
      setShowCreateForm(false);
      setSelectedQuotationId(created.id);
    } catch (err) {
      setFormError(getErrorMessage(err));
    }
  };

  const selected = detailQuery.data;
  const products = productsQuery.data?.items ?? [];

  const transitionActions: DocumentTransitionAction[] = [];
  if (selected) {
    if (selected.status === 'Draft' && canManage) {
      transitionActions.push({
        label: sendMutation.isPending ? 'Sending...' : 'Send Quotation',
        variant: 'primary',
        disabled: sendMutation.isPending,
        onClick: async () => {
          setActionError(null);
          try {
            await sendMutation.mutateAsync(selected.id);
          } catch (err) {
            setActionError(getErrorMessage(err));
          }
        }
      });
    }
    if (selected.status === 'Sent' && canConvert) {
      transitionActions.push({
        label: convertMutation.isPending ? 'Converting...' : 'Convert to Sales Order',
        variant: 'primary',
        disabled: convertMutation.isPending,
        onClick: async () => {
          setActionError(null);
          try {
            const order = await convertMutation.mutateAsync(selected.id);
            navigate(`/sales/orders/${order.id}`);
          } catch (err) {
            setActionError(getErrorMessage(err));
          }
        }
      });
    }
    if ((selected.status === 'Draft' || selected.status === 'Sent') && canManage) {
      transitionActions.push({
        label: cancelMutation.isPending ? 'Cancelling...' : 'Cancel Quotation',
        disabled: cancelMutation.isPending,
        confirmMessage: `Cancel quotation ${selected.quotationNumber}?`,
        onClick: async () => {
          setActionError(null);
          try {
            await cancelMutation.mutateAsync(selected.id);
          } catch (err) {
            setActionError(getErrorMessage(err));
          }
        }
      });
    }
  }

  const totalCount = quotationsQuery.data?.totalCount ?? 0;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader
        title="Sales Quotations"
        subtitle="Create customer quotes, send proposals, and convert accepted quotes to sales orders."
        actions={
          <PermissionGate permission="sales.quotations.manage">
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => {
                setShowCreateForm((prev) => !prev);
                setFormError(null);
              }}
            >
              {showCreateForm ? 'Close Form' : '+ New Quotation'}
            </button>
          </PermissionGate>
        }
      />

      {showCreateForm && (
        <PermissionGate permission="sales.quotations.manage">
          <form className="card" onSubmit={handleCreateSubmit} style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
            <div style={{ fontWeight: 600, fontSize: 16 }}>New Sales Quotation</div>
            {formError && <div className="alert-error">{formError}</div>}

            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', gap: 12 }}>
              <div>
                <label style={labelStyle} htmlFor="sq-customer">Customer *</label>
                <select
                  id="sq-customer"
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
                <label style={labelStyle} htmlFor="sq-date">Quotation Date *</label>
                <input
                  id="sq-date"
                  type="date"
                  value={quotationDate}
                  onChange={(e) => setQuotationDate(e.target.value)}
                  style={inputStyle}
                />
              </div>
              <div>
                <label style={labelStyle} htmlFor="sq-valid-until">Valid Until</label>
                <input
                  id="sq-valid-until"
                  type="date"
                  value={validUntil}
                  onChange={(e) => setValidUntil(e.target.value)}
                  style={inputStyle}
                />
              </div>
            </div>

            <DocumentLineEditor
              lines={lines}
              products={products}
              priceLabel="Unit Price"
              onChange={setLines}
            />

            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', gap: 16, flexWrap: 'wrap' }}>
              <div style={{ flex: 1, minWidth: 240 }}>
                <label style={labelStyle} htmlFor="sq-notes">Notes</label>
                <textarea
                  id="sq-notes"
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
                {createMutation.isPending ? 'Creating...' : 'Create Quotation'}
              </button>
            </div>
          </form>
        </PermissionGate>
      )}

      {selectedQuotationId && selected && (
        <div style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
          <DocumentSummaryHeader
            documentNumber={selected.quotationNumber}
            status={selected.status}
            partyLabel="Customer"
            partyName={selected.customerName}
            documentDate={selected.quotationDate}
            expectedDateLabel="Valid Until"
            expectedDate={selected.validUntil}
            currencyCode={selected.currencyCode}
          />

          {actionError && <div className="alert-error">{actionError}</div>}

          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 10 }}>
            <DocumentTransitionBar actions={transitionActions} />
            <div style={{ display: 'flex', gap: 8 }}>
              {selected.convertedSalesOrderId && (
                <Link to={`/sales/orders/${selected.convertedSalesOrderId}`} className="btn btn-primary">
                  View Sales Order
                </Link>
              )}
              <button type="button" className="btn" onClick={() => setSelectedQuotationId(null)}>
                Close Preview
              </button>
            </div>
          </div>

          <div className="card">
            <DocumentLineEditor
              lines={selected.lines.map((l) => ({
                key: l.id,
                productId: l.productId,
                quantity: String(l.quantity),
                unitPrice: String(l.unitPrice),
                taxRatePercent: String(l.taxRatePercent),
                notes: l.notes ?? ''
              }))}
              products={products}
              readOnly
              onChange={() => {}}
            />
          </div>

          <div style={{ display: 'flex', justifyContent: 'flex-end' }}>
            <DocumentTotalsCard
              subtotal={selected.subtotal}
              taxTotal={selected.taxTotal}
              grandTotal={selected.grandTotal}
              currencyCode={selected.currencyCode}
            />
          </div>
        </div>
      )}

      <div className="card" style={{ display: 'flex', gap: 12, alignItems: 'center', flexWrap: 'wrap' }}>
        <input
          type="search"
          aria-label="Search quotations"
          placeholder="Search quotation # or customer..."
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
          style={{ ...inputStyle, maxWidth: 180 }}
        >
          <option value="">All Statuses</option>
          <option value="Draft">Draft</option>
          <option value="Sent">Sent</option>
          <option value="Converted">Converted</option>
          <option value="Cancelled">Cancelled</option>
        </select>
      </div>

      {quotationsQuery.isLoading ? (
        <LoadingState label="Loading quotations..." />
      ) : quotationsQuery.isError ? (
        <ErrorState
          message={getErrorMessage(quotationsQuery.error)}
          onRetry={() => quotationsQuery.refetch()}
        />
      ) : (quotationsQuery.data?.items.length ?? 0) === 0 ? (
        <EmptyState
          title="No sales quotations found"
          description="Create a quotation to propose pricing and quantities to a customer."
        />
      ) : (
        <div className="card" style={{ padding: 0, overflowX: 'auto' }}>
          <table style={{ width: '100%', borderCollapse: 'collapse' }}>
            <thead>
              <tr style={{ borderBottom: '1px solid var(--color-border)', textAlign: 'left' }}>
                <th style={{ padding: '10px 14px' }}>Quotation #</th>
                <th style={{ padding: '10px 14px' }}>Customer</th>
                <th style={{ padding: '10px 14px' }}>Date</th>
                <th style={{ padding: '10px 14px' }}>Valid Until</th>
                <th style={{ padding: '10px 14px' }}>Status</th>
                <th style={{ padding: '10px 14px', textAlign: 'right' }}>Total</th>
                <th style={{ padding: '10px 14px', textAlign: 'right' }}>Actions</th>
              </tr>
            </thead>
            <tbody>
              {quotationsQuery.data!.items.map((q) => (
                <tr key={q.id} style={{ borderBottom: '1px solid var(--color-border)' }}>
                  <td style={{ padding: '10px 14px', fontFamily: 'var(--font-mono)', fontWeight: 600 }}>
                    {q.quotationNumber}
                  </td>
                  <td style={{ padding: '10px 14px' }}>{q.customerName}</td>
                  <td style={{ padding: '10px 14px' }}>{q.quotationDate}</td>
                  <td style={{ padding: '10px 14px' }}>{q.validUntil || '-'}</td>
                  <td style={{ padding: '10px 14px' }}>
                    <DocumentStatusBadge status={q.status} />
                  </td>
                  <td style={{ padding: '10px 14px', textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                    {formatCurrency(q.grandTotal, q.currencyCode)}
                  </td>
                  <td style={{ padding: '10px 14px', textAlign: 'right' }}>
                    <button
                      type="button"
                      className="btn"
                      onClick={() => {
                        setActionError(null);
                        setSelectedQuotationId(q.id);
                      }}
                    >
                      Inspect
                    </button>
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
