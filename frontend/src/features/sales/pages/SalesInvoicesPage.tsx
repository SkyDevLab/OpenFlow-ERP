import React, { useEffect, useMemo, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { SalesOrderLineDto } from '../../../api/salesApi';
import { CreateSalesInvoiceLineRequest } from '../../../api/salesInvoicesApi';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { ConfirmBanner } from '../../../components/ConfirmBanner';
import { EmptyState } from '../../../components/EmptyState';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import { DocumentStatusBadge } from '../../../components/documents/DocumentStatusBadge';
import { DocumentTotalsCard } from '../../../components/documents/DocumentTotalsCard';
import { formatCurrency, formatQuantity } from '../../inventory/inventoryFormatters';
import { useCustomersQuery } from '../hooks/useSales';
import {
  useCreateSalesInvoiceMutation,
  useSalesInvoicesQuery,
  useSalesOrderForInvoiceDetailQuery,
  useSalesOrdersForInvoicingQuery,
  useSalesPostableAccountsQuery
} from '../hooks/useSalesInvoices';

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

interface InvoiceDraftLine {
  salesOrderLineId: string;
  productSku: string;
  productName: string;
  unitAbbreviation: string;
  deliveredQuantity: number;
  invoicedQuantity: number;
  billableQuantity: number;
  unitPrice: number;
  quantity: string;
  discountAmount: string;
  taxRatePercent: string;
  revenueAccountCode: string;
}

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

function addDaysIso(days: number): string {
  const d = new Date();
  d.setDate(d.getDate() + days);
  return d.toISOString().slice(0, 10);
}

function formatDate(value: string): string {
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? value : date.toLocaleDateString();
}

function getInvoicedQty(line: SalesOrderLineDto): number {
  const extended = line as SalesOrderLineDto & {
    invoicedQuantity?: number;
    quantityInvoiced?: number;
  };
  return extended.invoicedQuantity ?? extended.quantityInvoiced ?? 0;
}

export function SalesInvoicesPage() {
  const navigate = useNavigate();

  const [customerFilter, setCustomerFilter] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const pageSize = 20;

  const [showCreateForm, setShowCreateForm] = useState(false);
  const [selectedOrderId, setSelectedOrderId] = useState('');
  const [invoiceDate, setInvoiceDate] = useState(todayIso);
  const [dueDate, setDueDate] = useState(() => addDaysIso(30));
  const [receivableAccountCode, setReceivableAccountCode] = useState('');
  const [taxAccountCode, setTaxAccountCode] = useState('');
  const [referenceNumber, setReferenceNumber] = useState('');
  const [notes, setNotes] = useState('');
  const [draftLines, setDraftLines] = useState<InvoiceDraftLine[]>([]);
  const [formError, setFormError] = useState<string | null>(null);
  const [bannerMessage, setBannerMessage] = useState<string | null>(null);

  const invoicesQuery = useSalesInvoicesQuery({
    customerId: customerFilter || undefined,
    status: statusFilter || undefined,
    search: search.trim() || undefined,
    page,
    pageSize
  });

  const customersQuery = useCustomersQuery({ isActive: true, page: 1, pageSize: 200 });
  const ordersQuery = useSalesOrdersForInvoicingQuery(showCreateForm);
  const selectedOrderQuery = useSalesOrderForInvoiceDetailQuery(
    selectedOrderId || undefined,
    showCreateForm
  );
  const accountsQuery = useSalesPostableAccountsQuery(showCreateForm);
  const createMutation = useCreateSalesInvoiceMutation();

  const postableAccounts = accountsQuery.data ?? [];

  const revenueAccounts = useMemo(() => {
    const rev = postableAccounts.filter((a) => a.type === 'Revenue');
    return rev.length > 0 ? rev : postableAccounts;
  }, [postableAccounts]);

  const receivableAccounts = useMemo(() => {
    const ar = postableAccounts.filter(
      (a) => a.controlAccountType === 'AccountsReceivable' || a.type === 'Asset'
    );
    return ar.length > 0 ? ar : postableAccounts;
  }, [postableAccounts]);

  const taxAccounts = useMemo(() => {
    const tax = postableAccounts.filter((a) => a.type === 'Liability');
    return tax.length > 0 ? tax : postableAccounts;
  }, [postableAccounts]);

  const defaultRevenueCode = revenueAccounts[0]?.code ?? '';

  const deliveredOrders = useMemo(() => {
    const items = ordersQuery.data?.items ?? [];
    return items.filter((o) => {
      const normalized = o.status.trim().toLowerCase();
      return (
        normalized === 'partiallydelivered' ||
        normalized === 'delivered' ||
        normalized === 'confirmed'
      );
    });
  }, [ordersQuery.data]);

  useEffect(() => {
    const order = selectedOrderQuery.data;
    if (!order) {
      setDraftLines([]);
      return;
    }

    const nextLines: InvoiceDraftLine[] = order.lines
      .map((line) => {
        const invoicedQty = getInvoicedQty(line);
        const billableQty = Math.max(0, line.quantityDelivered - invoicedQty);
        return {
          salesOrderLineId: line.id,
          productSku: line.productSku,
          productName: line.productName,
          unitAbbreviation: line.unitAbbreviation,
          deliveredQuantity: line.quantityDelivered,
          invoicedQuantity: invoicedQty,
          billableQuantity: billableQty,
          unitPrice: line.unitPrice,
          quantity: billableQty > 0 ? String(billableQty) : '0',
          discountAmount: '0',
          taxRatePercent: String(line.taxRatePercent ?? 0),
          revenueAccountCode: defaultRevenueCode
        };
      })
      .filter((l) => l.deliveredQuantity > 0);

    setDraftLines(nextLines);
  }, [selectedOrderQuery.data, defaultRevenueCode]);

  const computedTotals = useMemo(() => {
    let subtotal = 0;
    let taxTotal = 0;

    for (const line of draftLines) {
      const qty = Number.parseFloat(line.quantity) || 0;
      if (qty <= 0) continue;
      const discount = Math.max(0, Number.parseFloat(line.discountAmount) || 0);
      const taxRate = Math.max(0, Number.parseFloat(line.taxRatePercent) || 0);
      const lineSub = Math.max(0, qty * line.unitPrice - discount);
      const lineTax = lineSub * (taxRate / 100);
      subtotal += lineSub;
      taxTotal += lineTax;
    }

    subtotal = Math.round(subtotal * 10000) / 10000;
    taxTotal = Math.round(taxTotal * 10000) / 10000;
    return {
      subtotal,
      taxTotal,
      grandTotal: Math.round((subtotal + taxTotal) * 10000) / 10000
    };
  }, [draftLines]);

  const updateDraftLine = (index: number, patch: Partial<InvoiceDraftLine>) => {
    setDraftLines((prev) =>
      prev.map((item, idx) => (idx === index ? { ...item, ...patch } : item))
    );
  };

  const handleCreateInvoice = async (e: React.FormEvent) => {
    e.preventDefault();
    setFormError(null);

    if (!selectedOrderId) {
      setFormError('Please select a delivered sales order.');
      return;
    }
    if (!invoiceDate || !dueDate) {
      setFormError('Invoice date and due date are required.');
      return;
    }

    const linesToCreate: CreateSalesInvoiceLineRequest[] = [];
    for (const line of draftLines) {
      const qty = Number.parseFloat(line.quantity);
      if (!Number.isFinite(qty) || qty <= 0) continue;

      if (qty > line.billableQuantity) {
        setFormError(
          `Invoice quantity for ${line.productName} exceeds billable quantity (${formatQuantity(line.billableQuantity)}).`
        );
        return;
      }

      const discountAmount = Number.parseFloat(line.discountAmount) || 0;
      if (discountAmount < 0) {
        setFormError(`Discount cannot be negative for ${line.productName}.`);
        return;
      }

      const taxRatePercent = Number.parseFloat(line.taxRatePercent) || 0;
      if (taxRatePercent < 0) {
        setFormError(`Tax rate cannot be negative for ${line.productName}.`);
        return;
      }

      if (!line.revenueAccountCode.trim()) {
        setFormError(`Revenue account is required for ${line.productName}.`);
        return;
      }

      linesToCreate.push({
        salesOrderLineId: line.salesOrderLineId,
        quantity: qty,
        discountAmount,
        taxRatePercent,
        revenueAccountCode: line.revenueAccountCode.trim()
      });
    }

    if (linesToCreate.length === 0) {
      setFormError('At least one line with quantity greater than 0 is required.');
      return;
    }

    try {
      const created = await createMutation.mutateAsync({
        salesOrderId: selectedOrderId,
        req: {
          invoiceDate,
          dueDate,
          receivableAccountCode: receivableAccountCode.trim() || null,
          taxAccountCode: taxAccountCode.trim() || null,
          referenceNumber: referenceNumber.trim() || null,
          notes: notes.trim() || null,
          lines: linesToCreate
        }
      });
      setShowCreateForm(false);
      setBannerMessage(`Created invoice ${created.invoiceNumber}.`);
      navigate(`/sales/invoices/${created.id}`);
    } catch (error) {
      setFormError(getErrorMessage(error));
    }
  };

  const data = invoicesQuery.data;

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader
        title="Sales Invoices"
        subtitle="Manage customer invoices created from delivered sales orders."
        actions={
          <PermissionGate permission="sales.invoices.manage">
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => {
                setFormError(null);
                setShowCreateForm((v) => !v);
              }}
            >
              {showCreateForm ? 'Close' : '+ Create Invoice from Sales Order'}
            </button>
          </PermissionGate>
        }
      />

      {bannerMessage && (
        <ConfirmBanner title={bannerMessage} onDismiss={() => setBannerMessage(null)} />
      )}

      {showCreateForm && (
        <form
          onSubmit={handleCreateInvoice}
          className="card"
          style={{ display: 'flex', flexDirection: 'column', gap: 16 }}
        >
          <h2 style={{ margin: 0, fontSize: 16 }}>Create Invoice from Sales Order</h2>
          {formError && (
            <div
              style={{
                padding: '10px 12px',
                borderRadius: 'var(--radius-sm)',
                background: 'var(--color-danger-soft)',
                color: 'var(--color-danger)'
              }}
            >
              {formError}
            </div>
          )}

          <div
            style={{
              display: 'grid',
              gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))',
              gap: 12
            }}
          >
            <div>
              <label style={labelStyle} htmlFor="invoice-so-select">
                Sales Order *
              </label>
              <select
                id="invoice-so-select"
                style={inputStyle}
                value={selectedOrderId}
                onChange={(e) => setSelectedOrderId(e.target.value)}
                required
              >
                <option value="">Select a delivered sales order...</option>
                {deliveredOrders.map((order) => (
                  <option key={order.id} value={order.id}>
                    {order.orderNumber} — {order.customerName} ({order.status})
                  </option>
                ))}
              </select>
            </div>
            <div>
              <label style={labelStyle} htmlFor="invoice-date">
                Invoice Date *
              </label>
              <input
                id="invoice-date"
                type="date"
                style={inputStyle}
                value={invoiceDate}
                onChange={(e) => setInvoiceDate(e.target.value)}
                required
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="invoice-due-date">
                Due Date *
              </label>
              <input
                id="invoice-due-date"
                type="date"
                style={inputStyle}
                value={dueDate}
                onChange={(e) => setDueDate(e.target.value)}
                required
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="invoice-ref">
                Reference Number
              </label>
              <input
                id="invoice-ref"
                type="text"
                style={inputStyle}
                value={referenceNumber}
                onChange={(e) => setReferenceNumber(e.target.value)}
                placeholder="Optional customer ref"
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="invoice-ar-account">
                Receivable Account (optional)
              </label>
              <select
                id="invoice-ar-account"
                style={inputStyle}
                value={receivableAccountCode}
                onChange={(e) => setReceivableAccountCode(e.target.value)}
              >
                <option value="">Default AR Control Account</option>
                {receivableAccounts.map((acc) => (
                  <option key={acc.id} value={acc.code}>
                    {acc.code} — {acc.name}
                  </option>
                ))}
              </select>
            </div>
            <div>
              <label style={labelStyle} htmlFor="invoice-tax-account">
                Tax Account (optional)
              </label>
              <select
                id="invoice-tax-account"
                style={inputStyle}
                value={taxAccountCode}
                onChange={(e) => setTaxAccountCode(e.target.value)}
              >
                <option value="">Default Tax Account</option>
                {taxAccounts.map((acc) => (
                  <option key={acc.id} value={acc.code}>
                    {acc.code} — {acc.name}
                  </option>
                ))}
              </select>
            </div>
          </div>

          <div>
            <label style={labelStyle} htmlFor="invoice-notes">
              Notes
            </label>
            <textarea
              id="invoice-notes"
              rows={2}
              style={inputStyle}
              value={notes}
              onChange={(e) => setNotes(e.target.value)}
              placeholder="Optional invoice notes"
            />
          </div>

          {selectedOrderId && selectedOrderQuery.isLoading && (
            <LoadingState label="Loading sales order lines..." />
          )}

          {selectedOrderId && selectedOrderQuery.isError && (
            <ErrorState
              message={getErrorMessage(selectedOrderQuery.error)}
              onRetry={() => selectedOrderQuery.refetch()}
            />
          )}

          {selectedOrderId && selectedOrderQuery.data && draftLines.length === 0 && (
            <EmptyState
              title="No delivered lines available to invoice"
              description="Record a delivery on this sales order before creating an invoice."
            />
          )}

          {draftLines.length > 0 && (
            <div style={{ overflowX: 'auto' }}>
              <table className="data-table">
                <thead>
                  <tr>
                    <th>Product</th>
                    <th style={{ textAlign: 'right' }}>Delivered</th>
                    <th style={{ textAlign: 'right' }}>Invoiced</th>
                    <th style={{ textAlign: 'right' }}>Billable</th>
                    <th style={{ width: 110 }}>Qty</th>
                    <th style={{ textAlign: 'right' }}>Unit Price</th>
                    <th style={{ width: 110 }}>Discount</th>
                    <th style={{ width: 90 }}>Tax %</th>
                    <th style={{ minWidth: 200 }}>Revenue Account *</th>
                    <th style={{ textAlign: 'right' }}>Line Total</th>
                  </tr>
                </thead>
                <tbody>
                  {draftLines.map((line, idx) => {
                    const qty = Number.parseFloat(line.quantity) || 0;
                    const disc = Math.max(0, Number.parseFloat(line.discountAmount) || 0);
                    const taxRate = Math.max(0, Number.parseFloat(line.taxRatePercent) || 0);
                    const sub = Math.max(0, qty * line.unitPrice - disc);
                    const total = sub + sub * (taxRate / 100);

                    return (
                      <tr key={line.salesOrderLineId}>
                        <td>
                          <div style={{ fontWeight: 500 }}>{line.productName}</div>
                          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                            {line.productSku} ({line.unitAbbreviation})
                          </div>
                        </td>
                        <td style={{ textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                          {formatQuantity(line.deliveredQuantity)}
                        </td>
                        <td style={{ textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                          {formatQuantity(line.invoicedQuantity)}
                        </td>
                        <td style={{ textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                          {formatQuantity(line.billableQuantity)}
                        </td>
                        <td>
                          <input
                            type="number"
                            min={0}
                            max={line.billableQuantity}
                            step="any"
                            style={inputStyle}
                            value={line.quantity}
                            onChange={(e) => updateDraftLine(idx, { quantity: e.target.value })}
                            disabled={line.billableQuantity <= 0}
                          />
                        </td>
                        <td style={{ textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                          {formatCurrency(line.unitPrice, selectedOrderQuery.data?.currencyCode)}
                        </td>
                        <td>
                          <input
                            type="number"
                            min={0}
                            step="any"
                            style={inputStyle}
                            value={line.discountAmount}
                            onChange={(e) =>
                              updateDraftLine(idx, { discountAmount: e.target.value })
                            }
                          />
                        </td>
                        <td>
                          <input
                            type="number"
                            min={0}
                            step="any"
                            style={inputStyle}
                            value={line.taxRatePercent}
                            onChange={(e) =>
                              updateDraftLine(idx, { taxRatePercent: e.target.value })
                            }
                          />
                        </td>
                        <td>
                          <select
                            style={inputStyle}
                            value={line.revenueAccountCode}
                            onChange={(e) =>
                              updateDraftLine(idx, { revenueAccountCode: e.target.value })
                            }
                            required
                          >
                            <option value="">Select revenue account...</option>
                            {revenueAccounts.map((acc) => (
                              <option key={acc.id} value={acc.code}>
                                {acc.code} — {acc.name}
                              </option>
                            ))}
                          </select>
                        </td>
                        <td style={{ textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                          {formatCurrency(total, selectedOrderQuery.data?.currencyCode)}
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
              alignItems: 'flex-end',
              gap: 16,
              flexWrap: 'wrap'
            }}
          >
            <DocumentTotalsCard
              subtotal={computedTotals.subtotal}
              taxTotal={computedTotals.taxTotal}
              grandTotal={computedTotals.grandTotal}
              currencyCode={selectedOrderQuery.data?.currencyCode}
            />
            <div style={{ display: 'flex', gap: 8 }}>
              <button
                type="button"
                className="btn"
                onClick={() => setShowCreateForm(false)}
                disabled={createMutation.isPending}
              >
                Cancel
              </button>
              <button
                type="submit"
                className="btn btn-primary"
                disabled={createMutation.isPending || draftLines.length === 0}
              >
                {createMutation.isPending ? 'Creating...' : 'Create Draft Invoice'}
              </button>
            </div>
          </div>
        </form>
      )}

      <div
        className="card"
        style={{ display: 'flex', gap: 12, alignItems: 'flex-end', flexWrap: 'wrap' }}
      >
        <div style={{ flex: '1 1 220px' }}>
          <label style={labelStyle} htmlFor="invoice-search">
            Search
          </label>
          <input
            id="invoice-search"
            type="search"
            style={inputStyle}
            value={search}
            onChange={(e) => {
              setSearch(e.target.value);
              setPage(1);
            }}
            placeholder="Invoice #, SO #, customer..."
          />
        </div>
        <div style={{ minWidth: 200 }}>
          <label style={labelStyle} htmlFor="invoice-customer-filter">
            Customer
          </label>
          <select
            id="invoice-customer-filter"
            style={inputStyle}
            value={customerFilter}
            onChange={(e) => {
              setCustomerFilter(e.target.value);
              setPage(1);
            }}
          >
            <option value="">All customers</option>
            {(customersQuery.data?.items ?? []).map((c) => (
              <option key={c.id} value={c.id}>
                {c.name}
              </option>
            ))}
          </select>
        </div>
        <div style={{ minWidth: 180 }}>
          <label style={labelStyle} htmlFor="invoice-status-filter">
            Status
          </label>
          <select
            id="invoice-status-filter"
            style={inputStyle}
            value={statusFilter}
            onChange={(e) => {
              setStatusFilter(e.target.value);
              setPage(1);
            }}
          >
            <option value="">All statuses</option>
            <option value="Draft">Draft</option>
            <option value="Submitted">Submitted</option>
            <option value="Posted">Posted</option>
            <option value="PartiallyPaid">Partially Paid</option>
            <option value="Paid">Paid</option>
            <option value="Cancelled">Cancelled</option>
          </select>
        </div>
      </div>

      {invoicesQuery.isLoading && <LoadingState label="Loading sales invoices..." />}

      {invoicesQuery.isError && (
        <ErrorState
          message={getErrorMessage(invoicesQuery.error)}
          onRetry={() => invoicesQuery.refetch()}
        />
      )}

      {data && data.items.length === 0 && (
        <EmptyState
          title="No sales invoices found"
          description="Create an invoice from a delivered sales order or adjust your filters."
        />
      )}

      {data && data.items.length > 0 && (
        <div className="card" style={{ padding: 0, overflowX: 'auto' }}>
          <table className="data-table">
            <thead>
              <tr>
                <th>Invoice #</th>
                <th>Customer</th>
                <th>SO #</th>
                <th>Invoice Date</th>
                <th>Due Date</th>
                <th style={{ textAlign: 'right' }}>Grand Total</th>
                <th style={{ textAlign: 'right' }}>Outstanding</th>
                <th>Status</th>
              </tr>
            </thead>
            <tbody>
              {data.items.map((inv) => (
                <tr key={inv.id}>
                  <td>
                    <Link
                      to={`/sales/invoices/${inv.id}`}
                      style={{ fontWeight: 600, fontFamily: 'var(--font-mono)' }}
                    >
                      {inv.invoiceNumber}
                    </Link>
                  </td>
                  <td>{inv.customerName}</td>
                  <td>
                    {inv.salesOrderId ? (
                      <Link to={`/sales/orders/${inv.salesOrderId}`}>
                        {inv.salesOrderNumber ?? inv.salesOrderId}
                      </Link>
                    ) : (
                      '—'
                    )}
                  </td>
                  <td>{formatDate(inv.invoiceDate)}</td>
                  <td>{formatDate(inv.dueDate)}</td>
                  <td style={{ textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                    {formatCurrency(inv.grandTotal, inv.currencyCode)}
                  </td>
                  <td style={{ textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                    {formatCurrency(inv.outstandingAmount, inv.currencyCode)}
                  </td>
                  <td>
                    <DocumentStatusBadge status={String(inv.status)} />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>

          <div
            style={{
              display: 'flex',
              justifyContent: 'space-between',
              alignItems: 'center',
              padding: '12px 16px',
              borderTop: '1px solid var(--color-border)'
            }}
          >
            {(() => {
              const totalPages = Math.max(1, Math.ceil(data.totalCount / data.pageSize));
              return (
                <>
                  <span style={{ color: 'var(--color-text-muted)', fontSize: 13 }}>
                    Page {data.page} of {totalPages} ({data.totalCount} total)
                  </span>
                  <div style={{ display: 'flex', gap: 8 }}>
                    <button
                      type="button"
                      className="btn"
                      disabled={data.page <= 1}
                      onClick={() => setPage((p) => Math.max(1, p - 1))}
                    >
                      Previous
                    </button>
                    <button
                      type="button"
                      className="btn"
                      disabled={data.page >= totalPages}
                      onClick={() => setPage((p) => p + 1)}
                    >
                      Next
                    </button>
                  </div>
                </>
              );
            })()}
          </div>
        </div>
      )}
    </div>
  );
}
