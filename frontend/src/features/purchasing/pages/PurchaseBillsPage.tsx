import React, { useEffect, useMemo, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { CreatePurchaseBillLineRequest } from '../../../api/purchaseBillsApi';
import { normalizePurchaseOrderStatus, PurchaseOrderLineDto } from '../../../api/purchasingApi';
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
import { useSuppliersQuery } from '../hooks/usePurchasing';
import {
  useCreatePurchaseBillMutation,
  usePurchaseBillsQuery,
  usePurchaseOrderForBillDetailQuery,
  usePurchaseOrdersForBillingQuery,
  usePurchasingPostableAccountsQuery
} from '../hooks/usePurchaseBills';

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

interface BillDraftLine {
  purchaseOrderLineId: string;
  productSku: string;
  productName: string;
  unitAbbreviation: string;
  receivedQuantity: number;
  billedQuantity: number;
  billableQuantity: number;
  unitPrice: number;
  quantity: string;
  discountAmount: string;
  taxRatePercent: string;
  expenseAccountCode: string;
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

function getBilledQty(line: PurchaseOrderLineDto): number {
  const extended = line as PurchaseOrderLineDto & {
    billedQuantity?: number;
    quantityBilled?: number;
  };
  return extended.billedQuantity ?? extended.quantityBilled ?? 0;
}

export function PurchaseBillsPage() {
  const navigate = useNavigate();

  const [supplierFilter, setSupplierFilter] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const pageSize = 20;

  const [showCreateForm, setShowCreateForm] = useState(false);
  const [selectedOrderId, setSelectedOrderId] = useState('');
  const [goodsReceiptId, setGoodsReceiptId] = useState('');
  const [supplierInvoiceNumber, setSupplierInvoiceNumber] = useState('');
  const [billDate, setBillDate] = useState(todayIso);
  const [dueDate, setDueDate] = useState(() => addDaysIso(30));
  const [payableAccountCode, setPayableAccountCode] = useState('');
  const [taxAccountCode, setTaxAccountCode] = useState('');
  const [notes, setNotes] = useState('');
  const [draftLines, setDraftLines] = useState<BillDraftLine[]>([]);
  const [formError, setFormError] = useState<string | null>(null);
  const [bannerMessage, setBannerMessage] = useState<string | null>(null);

  const billsQuery = usePurchaseBillsQuery({
    supplierId: supplierFilter || undefined,
    status: statusFilter || undefined,
    search: search.trim() || undefined,
    page,
    pageSize
  });

  const suppliersQuery = useSuppliersQuery({ isActive: true, page: 1, pageSize: 200 });
  const ordersQuery = usePurchaseOrdersForBillingQuery(showCreateForm);
  const selectedOrderQuery = usePurchaseOrderForBillDetailQuery(
    selectedOrderId || undefined,
    showCreateForm
  );
  const accountsQuery = usePurchasingPostableAccountsQuery(showCreateForm);
  const createMutation = useCreatePurchaseBillMutation();

  const postableAccounts = accountsQuery.data ?? [];

  const expenseAccounts = useMemo(() => {
    const exp = postableAccounts.filter((a) => a.type === 'Expense' || a.type === 'Asset');
    return exp.length > 0 ? exp : postableAccounts;
  }, [postableAccounts]);

  const payableAccounts = useMemo(() => {
    const ap = postableAccounts.filter(
      (a) => a.controlAccountType === 'AccountsPayable' || a.type === 'Liability'
    );
    return ap.length > 0 ? ap : postableAccounts;
  }, [postableAccounts]);

  const taxAccounts = useMemo(() => {
    const tax = postableAccounts.filter((a) => a.type === 'Asset' || a.type === 'Liability');
    return tax.length > 0 ? tax : postableAccounts;
  }, [postableAccounts]);

  const defaultExpenseCode = expenseAccounts[0]?.code ?? '';

  const receivedOrders = useMemo(() => {
    const items = ordersQuery.data?.items ?? [];
    return items.filter((o) => {
      const normalized = normalizePurchaseOrderStatus(o.status);
      return (
        normalized === 'partiallyreceived' ||
        normalized === 'received' ||
        normalized === 'submitted'
      );
    });
  }, [ordersQuery.data]);

  useEffect(() => {
    const order = selectedOrderQuery.data;
    if (!order) {
      setDraftLines([]);
      setGoodsReceiptId('');
      return;
    }

    const nextLines: BillDraftLine[] = order.lines
      .map((line) => {
        const billedQty = getBilledQty(line);
        const billableQty = Math.max(0, line.receivedQuantity - billedQty);
        return {
          purchaseOrderLineId: line.id,
          productSku: line.productSku,
          productName: line.productName,
          unitAbbreviation: line.unitAbbreviation,
          receivedQuantity: line.receivedQuantity,
          billedQuantity: billedQty,
          billableQuantity: billableQty,
          unitPrice: line.unitPrice,
          quantity: billableQty > 0 ? String(billableQty) : '0',
          discountAmount: '0',
          taxRatePercent: String(line.taxRatePercent ?? 0),
          expenseAccountCode: defaultExpenseCode
        };
      })
      .filter((l) => l.receivedQuantity > 0);

    setDraftLines(nextLines);
  }, [selectedOrderQuery.data, defaultExpenseCode]);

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

  const updateDraftLine = (index: number, patch: Partial<BillDraftLine>) => {
    setDraftLines((prev) =>
      prev.map((item, idx) => (idx === index ? { ...item, ...patch } : item))
    );
  };

  const handleCreateBill = async (e: React.FormEvent) => {
    e.preventDefault();
    setFormError(null);

    if (!selectedOrderId) {
      setFormError('Please select a received purchase order.');
      return;
    }
    if (!supplierInvoiceNumber.trim()) {
      setFormError('Supplier invoice number is required.');
      return;
    }
    if (!billDate || !dueDate) {
      setFormError('Bill date and due date are required.');
      return;
    }

    const selectedReceipt = selectedOrderQuery.data?.receipts.find((r) => r.id === goodsReceiptId);

    const linesToCreate: CreatePurchaseBillLineRequest[] = [];
    for (const line of draftLines) {
      const qty = Number.parseFloat(line.quantity);
      if (!Number.isFinite(qty) || qty <= 0) continue;

      if (qty > line.billableQuantity) {
        setFormError(
          `Bill quantity for ${line.productName} exceeds billable quantity (${formatQuantity(line.billableQuantity)}).`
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

      if (!line.expenseAccountCode.trim()) {
        setFormError(`Expense account is required for ${line.productName}.`);
        return;
      }

      const receiptLine = selectedReceipt?.lines.find(
        (rl) => rl.purchaseOrderLineId === line.purchaseOrderLineId
      );

      linesToCreate.push({
        purchaseOrderLineId: line.purchaseOrderLineId,
        goodsReceiptLineId: receiptLine?.id ?? null,
        quantity: qty,
        discountAmount,
        taxRatePercent,
        expenseAccountCode: line.expenseAccountCode.trim()
      });
    }

    if (linesToCreate.length === 0) {
      setFormError('At least one line with quantity greater than 0 is required.');
      return;
    }

    try {
      const created = await createMutation.mutateAsync({
        purchaseOrderId: selectedOrderId,
        req: {
          supplierInvoiceNumber: supplierInvoiceNumber.trim(),
          goodsReceiptId: goodsReceiptId || null,
          billDate,
          dueDate,
          payableAccountCode: payableAccountCode.trim() || null,
          taxAccountCode: taxAccountCode.trim() || null,
          notes: notes.trim() || null,
          lines: linesToCreate
        }
      });
      setShowCreateForm(false);
      setBannerMessage(`Created bill ${created.billNumber}.`);
      navigate(`/purchasing/bills/${created.id}`);
    } catch (error) {
      setFormError(getErrorMessage(error));
    }
  };

  const data = billsQuery.data;

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader
        title="Purchase Bills"
        subtitle="Manage supplier bills created from received purchase orders."
        actions={
          <PermissionGate permission="purchasing.bills.manage">
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => {
                setFormError(null);
                setShowCreateForm((v) => !v);
              }}
            >
              {showCreateForm ? 'Close' : '+ Create Bill from Purchase Order'}
            </button>
          </PermissionGate>
        }
      />

      {bannerMessage && (
        <ConfirmBanner title={bannerMessage} onDismiss={() => setBannerMessage(null)} />
      )}

      {showCreateForm && (
        <form
          onSubmit={handleCreateBill}
          className="card"
          style={{ display: 'flex', flexDirection: 'column', gap: 16 }}
        >
          <h2 style={{ margin: 0, fontSize: 16 }}>Create Bill from Purchase Order</h2>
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
              <label style={labelStyle} htmlFor="bill-po-select">
                Purchase Order *
              </label>
              <select
                id="bill-po-select"
                style={inputStyle}
                value={selectedOrderId}
                onChange={(e) => setSelectedOrderId(e.target.value)}
                required
              >
                <option value="">Select a received purchase order...</option>
                {receivedOrders.map((order) => (
                  <option key={order.id} value={order.id}>
                    {order.orderNumber} — {order.supplierName} ({String(order.status)})
                  </option>
                ))}
              </select>
            </div>
            <div>
              <label style={labelStyle} htmlFor="bill-supplier-inv">
                Supplier Invoice Number *
              </label>
              <input
                id="bill-supplier-inv"
                type="text"
                style={inputStyle}
                value={supplierInvoiceNumber}
                onChange={(e) => setSupplierInvoiceNumber(e.target.value)}
                placeholder="e.g. SUP-INV-1042"
                required
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="bill-receipt-select">
                Goods Receipt (optional)
              </label>
              <select
                id="bill-receipt-select"
                style={inputStyle}
                value={goodsReceiptId}
                onChange={(e) => setGoodsReceiptId(e.target.value)}
                disabled={!selectedOrderQuery.data}
              >
                <option value="">All receipts / None specified</option>
                {(selectedOrderQuery.data?.receipts ?? []).map((r) => (
                  <option key={r.id} value={r.id}>
                    {r.receiptNumber} ({formatDate(r.receiptDate)})
                  </option>
                ))}
              </select>
            </div>
            <div>
              <label style={labelStyle} htmlFor="bill-date">
                Bill Date *
              </label>
              <input
                id="bill-date"
                type="date"
                style={inputStyle}
                value={billDate}
                onChange={(e) => setBillDate(e.target.value)}
                required
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="bill-due-date">
                Due Date *
              </label>
              <input
                id="bill-due-date"
                type="date"
                style={inputStyle}
                value={dueDate}
                onChange={(e) => setDueDate(e.target.value)}
                required
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="bill-ap-account">
                Payable Account (optional)
              </label>
              <select
                id="bill-ap-account"
                style={inputStyle}
                value={payableAccountCode}
                onChange={(e) => setPayableAccountCode(e.target.value)}
              >
                <option value="">Default AP Control Account</option>
                {payableAccounts.map((acc) => (
                  <option key={acc.id} value={acc.code}>
                    {acc.code} — {acc.name}
                  </option>
                ))}
              </select>
            </div>
            <div>
              <label style={labelStyle} htmlFor="bill-tax-account">
                Tax Account (optional)
              </label>
              <select
                id="bill-tax-account"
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
            <label style={labelStyle} htmlFor="bill-notes">
              Notes
            </label>
            <textarea
              id="bill-notes"
              rows={2}
              style={inputStyle}
              value={notes}
              onChange={(e) => setNotes(e.target.value)}
              placeholder="Optional bill notes"
            />
          </div>

          {selectedOrderId && selectedOrderQuery.isLoading && (
            <LoadingState label="Loading purchase order lines..." />
          )}

          {selectedOrderId && selectedOrderQuery.isError && (
            <ErrorState
              message={getErrorMessage(selectedOrderQuery.error)}
              onRetry={() => selectedOrderQuery.refetch()}
            />
          )}

          {selectedOrderId && selectedOrderQuery.data && draftLines.length === 0 && (
            <EmptyState
              title="No received lines available to bill"
              description="Record a goods receipt on this purchase order before creating a bill."
            />
          )}

          {draftLines.length > 0 && (
            <div style={{ overflowX: 'auto' }}>
              <table className="data-table">
                <thead>
                  <tr>
                    <th>Product</th>
                    <th style={{ textAlign: 'right' }}>Received</th>
                    <th style={{ textAlign: 'right' }}>Billed</th>
                    <th style={{ textAlign: 'right' }}>Billable</th>
                    <th style={{ width: 110 }}>Qty</th>
                    <th style={{ textAlign: 'right' }}>Unit Price</th>
                    <th style={{ width: 110 }}>Discount</th>
                    <th style={{ width: 90 }}>Tax %</th>
                    <th style={{ minWidth: 200 }}>Expense Account *</th>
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
                      <tr key={line.purchaseOrderLineId}>
                        <td>
                          <div style={{ fontWeight: 500 }}>{line.productName}</div>
                          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                            {line.productSku} ({line.unitAbbreviation})
                          </div>
                        </td>
                        <td style={{ textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                          {formatQuantity(line.receivedQuantity)}
                        </td>
                        <td style={{ textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                          {formatQuantity(line.billedQuantity)}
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
                            value={line.expenseAccountCode}
                            onChange={(e) =>
                              updateDraftLine(idx, { expenseAccountCode: e.target.value })
                            }
                            required
                          >
                            <option value="">Select expense account...</option>
                            {expenseAccounts.map((acc) => (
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
                {createMutation.isPending ? 'Creating...' : 'Create Draft Bill'}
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
          <label style={labelStyle} htmlFor="bill-search">
            Search
          </label>
          <input
            id="bill-search"
            type="search"
            style={inputStyle}
            value={search}
            onChange={(e) => {
              setSearch(e.target.value);
              setPage(1);
            }}
            placeholder="Bill #, supplier invoice #, PO #, supplier..."
          />
        </div>
        <div style={{ minWidth: 200 }}>
          <label style={labelStyle} htmlFor="bill-supplier-filter">
            Supplier
          </label>
          <select
            id="bill-supplier-filter"
            style={inputStyle}
            value={supplierFilter}
            onChange={(e) => {
              setSupplierFilter(e.target.value);
              setPage(1);
            }}
          >
            <option value="">All suppliers</option>
            {(suppliersQuery.data?.items ?? []).map((s) => (
              <option key={s.id} value={s.id}>
                {s.name}
              </option>
            ))}
          </select>
        </div>
        <div style={{ minWidth: 180 }}>
          <label style={labelStyle} htmlFor="bill-status-filter">
            Status
          </label>
          <select
            id="bill-status-filter"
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

      {billsQuery.isLoading && <LoadingState label="Loading purchase bills..." />}

      {billsQuery.isError && (
        <ErrorState
          message={getErrorMessage(billsQuery.error)}
          onRetry={() => billsQuery.refetch()}
        />
      )}

      {data && data.items.length === 0 && (
        <EmptyState
          title="No purchase bills found"
          description="Create a bill from a received purchase order or adjust your filters."
        />
      )}

      {data && data.items.length > 0 && (
        <div className="card" style={{ padding: 0, overflowX: 'auto' }}>
          <table className="data-table">
            <thead>
              <tr>
                <th>Bill #</th>
                <th>Supplier Invoice #</th>
                <th>Supplier</th>
                <th>PO #</th>
                <th>Bill Date</th>
                <th>Due Date</th>
                <th style={{ textAlign: 'right' }}>Grand Total</th>
                <th style={{ textAlign: 'right' }}>Outstanding</th>
                <th>Status</th>
              </tr>
            </thead>
            <tbody>
              {data.items.map((bill) => (
                <tr key={bill.id}>
                  <td>
                    <Link
                      to={`/purchasing/bills/${bill.id}`}
                      style={{ fontWeight: 600, fontFamily: 'var(--font-mono)' }}
                    >
                      {bill.billNumber}
                    </Link>
                  </td>
                  <td style={{ fontFamily: 'var(--font-mono)' }}>{bill.supplierInvoiceNumber}</td>
                  <td>{bill.supplierName}</td>
                  <td>
                    {bill.purchaseOrderId ? (
                      <Link to={`/purchasing/orders/${bill.purchaseOrderId}`}>
                        {bill.purchaseOrderNumber ?? bill.purchaseOrderId}
                      </Link>
                    ) : (
                      '—'
                    )}
                  </td>
                  <td>{formatDate(bill.billDate)}</td>
                  <td>{formatDate(bill.dueDate)}</td>
                  <td style={{ textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                    {formatCurrency(bill.grandTotal, bill.currencyCode)}
                  </td>
                  <td style={{ textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                    {formatCurrency(bill.outstandingAmount, bill.currencyCode)}
                  </td>
                  <td>
                    <DocumentStatusBadge status={String(bill.status)} />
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
