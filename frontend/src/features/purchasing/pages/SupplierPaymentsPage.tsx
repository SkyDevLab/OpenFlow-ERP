import React, { useMemo, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import {
  computeTotalAllocated,
  computeUnappliedAmount,
  normalizeSupplierPaymentStatus,
  SupplierPaymentAllocationInput,
  SupplierPaymentDto
} from '../../../api/supplierPaymentsApi';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { usePermission } from '../../../auth/usePermission';
import { ConfirmBanner } from '../../../components/ConfirmBanner';
import { EmptyState } from '../../../components/EmptyState';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import { DocumentStatusBadge } from '../../../components/documents/DocumentStatusBadge';
import { formatCurrency, formatDateTime } from '../../inventory/inventoryFormatters';
import {
  useActiveSuppliersForPaymentsQuery,
  useCashBankAssetAccountsQuery,
  useCreateSupplierPaymentMutation,
  useSupplierPayableBillsQuery,
  useSupplierPaymentsQuery
} from '../hooks/useSupplierPayments';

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

const PAYMENT_METHODS = ['BankTransfer', 'Check', 'Cash', 'Wire', 'Card', 'Other'] as const;

function todayIso(): string {
  return new Date().toISOString().slice(0, 10);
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

export function SupplierPaymentsPage() {
  const { hasPermission } = usePermission();
  const canManage = hasPermission('purchasing.payments.manage');

  const [search, setSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const [supplierFilter, setSupplierFilter] = useState('');
  const [page, setPage] = useState(1);
  const pageSize = 20;

  const [showCreateForm, setShowCreateForm] = useState(false);
  const [selectedSupplierId, setSelectedSupplierId] = useState('');
  const [paymentDate, setPaymentDate] = useState(todayIso());
  const [paymentMethod, setPaymentMethod] = useState<string>('BankTransfer');
  const [amountInput, setAmountInput] = useState('');
  const [cashOrBankAccountCode, setCashOrBankAccountCode] = useState('');
  const [payableAccountCode, setPayableAccountCode] = useState('');
  const [referenceNumber, setReferenceNumber] = useState('');
  const [notes, setNotes] = useState('');
  const [allocationInputs, setAllocationInputs] = useState<Record<string, string>>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [createdPayment, setCreatedPayment] = useState<SupplierPaymentDto | null>(null);

  const idempotencyKeyRef = useRef<string>(crypto.randomUUID());

  const paymentsQuery = useSupplierPaymentsQuery({
    search: search.trim() || undefined,
    status: statusFilter || undefined,
    supplierId: supplierFilter || undefined,
    page,
    pageSize
  });

  const suppliersQuery = useActiveSuppliersForPaymentsQuery(true);
  const payableBillsQuery = useSupplierPayableBillsQuery(
    selectedSupplierId || undefined,
    showCreateForm && canManage
  );
  const cashAccountsQuery = useCashBankAssetAccountsQuery(showCreateForm && canManage);
  const createMutation = useCreateSupplierPaymentMutation();

  const suppliers = suppliersQuery.data?.items ?? [];
  const selectedSupplier = useMemo(
    () => suppliers.find((s) => s.id === selectedSupplierId),
    [suppliers, selectedSupplierId]
  );

  const payableBills = payableBillsQuery.data ?? [];
  const cashAccounts = cashAccountsQuery.data ?? [];

  const parsedAmount = useMemo(() => {
    const val = Number(amountInput);
    return Number.isFinite(val) ? val : 0;
  }, [amountInput]);

  const activeAllocations: SupplierPaymentAllocationInput[] = useMemo(() => {
    const list: SupplierPaymentAllocationInput[] = [];
    for (const bill of payableBills) {
      const raw = allocationInputs[bill.id];
      if (!raw) continue;
      const val = Number(raw);
      if (Number.isFinite(val) && val > 0) {
        list.push({ purchaseBillId: bill.id, allocatedAmount: val });
      }
    }
    return list;
  }, [payableBills, allocationInputs]);

  const totalAllocated = useMemo(
    () => computeTotalAllocated(activeAllocations),
    [activeAllocations]
  );

  const unappliedAmount = useMemo(
    () => computeUnappliedAmount(parsedAmount, activeAllocations),
    [parsedAmount, activeAllocations]
  );

  const handleSupplierChange = (supplierId: string) => {
    setSelectedSupplierId(supplierId);
    setAllocationInputs({});
    setFormError(null);
  };

  const handleFillBill = (billId: string, outstandingAmount: number) => {
    const currentForBill = Number(allocationInputs[billId] || 0);
    const otherAllocated = totalAllocated - (Number.isFinite(currentForBill) ? currentForBill : 0);
    const remainingPayment = Math.max(0, parsedAmount - otherAllocated);
    const suggested = parsedAmount > 0 ? Math.min(outstandingAmount, remainingPayment) : outstandingAmount;
    setAllocationInputs((prev) => ({
      ...prev,
      [billId]: suggested > 0 ? String(Math.round(suggested * 10000) / 10000) : ''
    }));
  };

  const resetForm = () => {
    setSelectedSupplierId('');
    setPaymentDate(todayIso());
    setPaymentMethod('BankTransfer');
    setAmountInput('');
    setCashOrBankAccountCode('');
    setPayableAccountCode('');
    setReferenceNumber('');
    setNotes('');
    setAllocationInputs({});
    setFormError(null);
    idempotencyKeyRef.current = crypto.randomUUID();
  };

  const handleCreateSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setFormError(null);

    if (!selectedSupplierId) {
      setFormError('Please select a supplier.');
      return;
    }
    if (!paymentDate) {
      setFormError('Payment date is required.');
      return;
    }
    if (!Number.isFinite(parsedAmount) || parsedAmount <= 0) {
      setFormError('Payment amount must be greater than zero.');
      return;
    }
    if (!cashOrBankAccountCode.trim()) {
      setFormError('Please select a Cash/Bank Asset account.');
      return;
    }

    for (const bill of payableBills) {
      const raw = allocationInputs[bill.id];
      if (!raw) continue;
      const val = Number(raw);
      if (!Number.isFinite(val) || val < 0) {
        setFormError(`Allocation for bill ${bill.billNumber} must be a valid non-negative number.`);
        return;
      }
      if (val > bill.outstandingAmount) {
        setFormError(
          `Allocation for bill ${bill.billNumber} (${val}) cannot exceed its outstanding amount (${bill.outstandingAmount}).`
        );
        return;
      }
    }

    if (totalAllocated > parsedAmount) {
      setFormError(
        `Total allocated (${totalAllocated}) cannot exceed the payment amount (${parsedAmount}).`
      );
      return;
    }

    try {
      const created = await createMutation.mutateAsync({
        req: {
          supplierId: selectedSupplierId,
          paymentDate,
          amount: parsedAmount,
          cashOrBankAccountCode: cashOrBankAccountCode.trim(),
          paymentMethod,
          currencyCode: selectedSupplier?.currencyCode || undefined,
          payableAccountCode: payableAccountCode.trim() || undefined,
          referenceNumber: referenceNumber.trim() || undefined,
          notes: notes.trim() || undefined,
          allocations: activeAllocations.length > 0 ? activeAllocations : undefined
        },
        idempotencyKey: idempotencyKeyRef.current
      });
      setCreatedPayment(created);
      resetForm();
      setShowCreateForm(false);
    } catch (err) {
      setFormError(getErrorMessage(err));
    }
  };

  const payments = paymentsQuery.data?.items ?? [];
  const totalCount = paymentsQuery.data?.totalCount ?? 0;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader
        title="Supplier Payments"
        subtitle="Record supplier payments, allocate against posted bills, and post to the general ledger."
        actions={
          <PermissionGate permission="purchasing.payments.manage">
            <button
              type="button"
              className={showCreateForm ? 'btn' : 'btn btn-primary'}
              onClick={() => {
                setShowCreateForm((prev) => !prev);
                setFormError(null);
              }}
            >
              {showCreateForm ? 'Close Form' : 'New Supplier Payment'}
            </button>
          </PermissionGate>
        }
      />

      {createdPayment && (
        <ConfirmBanner
          title={`Payment ${createdPayment.paymentNumber} created`}
          message={`Amount: ${formatCurrency(createdPayment.amount, createdPayment.currencyCode)} · Status: ${normalizeSupplierPaymentStatus(createdPayment.status)}`}
          onDismiss={() => setCreatedPayment(null)}
        >
          <Link to={`/purchasing/payments/${createdPayment.id}`} style={{ fontWeight: 600 }}>
            View Payment Details
          </Link>
        </ConfirmBanner>
      )}

      {showCreateForm && canManage && (
        <form
          onSubmit={handleCreateSubmit}
          className="card"
          style={{ display: 'flex', flexDirection: 'column', gap: 16 }}
        >
          <h2 style={{ margin: 0, fontSize: 17 }}>Create Supplier Payment</h2>

          {formError && <ErrorState message={formError} />}

          <div
            style={{
              display: 'grid',
              gridTemplateColumns: 'repeat(auto-fit, minmax(210px, 1fr))',
              gap: 12
            }}
          >
            <div>
              <label htmlFor="sp-supplier" style={labelStyle}>
                Supplier *
              </label>
              <select
                id="sp-supplier"
                value={selectedSupplierId}
                onChange={(e) => handleSupplierChange(e.target.value)}
                style={inputStyle}
                required
              >
                <option value="">Select supplier...</option>
                {suppliers.map((s) => (
                  <option key={s.id} value={s.id}>
                    {s.code} — {s.name} ({s.currencyCode})
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label htmlFor="sp-date" style={labelStyle}>
                Payment Date *
              </label>
              <input
                id="sp-date"
                type="date"
                value={paymentDate}
                onChange={(e) => setPaymentDate(e.target.value)}
                style={inputStyle}
                required
              />
            </div>

            <div>
              <label htmlFor="sp-method" style={labelStyle}>
                Payment Method *
              </label>
              <select
                id="sp-method"
                value={paymentMethod}
                onChange={(e) => setPaymentMethod(e.target.value)}
                style={inputStyle}
              >
                {PAYMENT_METHODS.map((method) => (
                  <option key={method} value={method}>
                    {method}
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label htmlFor="sp-amount" style={labelStyle}>
                Payment Amount *
              </label>
              <input
                id="sp-amount"
                type="number"
                step="0.01"
                min="0.01"
                placeholder="0.00"
                value={amountInput}
                onChange={(e) => setAmountInput(e.target.value)}
                style={inputStyle}
                required
              />
            </div>

            <div>
              <label htmlFor="sp-cash-account" style={labelStyle}>
                Cash / Bank Account (Asset) *
              </label>
              <select
                id="sp-cash-account"
                value={cashOrBankAccountCode}
                onChange={(e) => setCashOrBankAccountCode(e.target.value)}
                style={inputStyle}
                required
              >
                <option value="">Select Asset account...</option>
                {cashAccounts.map((acc) => (
                  <option key={acc.id} value={acc.code}>
                    {acc.code} — {acc.name}
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label htmlFor="sp-reference" style={labelStyle}>
                Reference #
              </label>
              <input
                id="sp-reference"
                type="text"
                placeholder="Check / Wire reference"
                value={referenceNumber}
                onChange={(e) => setReferenceNumber(e.target.value)}
                style={inputStyle}
              />
            </div>

            <div>
              <label htmlFor="sp-payable-account" style={labelStyle}>
                Payable Account Code (Optional)
              </label>
              <input
                id="sp-payable-account"
                type="text"
                placeholder="Default AP control account"
                value={payableAccountCode}
                onChange={(e) => setPayableAccountCode(e.target.value)}
                style={inputStyle}
              />
            </div>

            <div>
              <label htmlFor="sp-notes" style={labelStyle}>
                Notes
              </label>
              <input
                id="sp-notes"
                type="text"
                placeholder="Optional payment notes"
                value={notes}
                onChange={(e) => setNotes(e.target.value)}
                style={inputStyle}
              />
            </div>
          </div>

          {selectedSupplierId && (
            <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
              <h3 style={{ margin: 0, fontSize: 15 }}>
                Allocate to Outstanding Bills
              </h3>
              {payableBillsQuery.isLoading ? (
                <LoadingState label="Loading supplier outstanding bills..." />
              ) : payableBillsQuery.isError ? (
                <ErrorState
                  message={getErrorMessage(payableBillsQuery.error)}
                  onRetry={() => payableBillsQuery.refetch()}
                />
              ) : payableBills.length === 0 ? (
                <EmptyState
                  title="No outstanding posted bills"
                  description="This supplier has no posted bills with an open balance. You can still record an unapplied payment."
                />
              ) : (
                <div style={{ overflowX: 'auto' }}>
                  <table className="table">
                    <thead>
                      <tr>
                        <th>Bill #</th>
                        <th>Supplier Invoice #</th>
                        <th>Bill Date</th>
                        <th>Due Date</th>
                        <th>Grand Total</th>
                        <th>Outstanding</th>
                        <th>Allocate Amount</th>
                        <th />
                      </tr>
                    </thead>
                    <tbody>
                      {payableBills.map((bill) => (
                        <tr key={bill.id}>
                          <td style={{ fontFamily: 'var(--font-mono)' }}>{bill.billNumber}</td>
                          <td>{bill.supplierInvoiceNumber || '-'}</td>
                          <td>{bill.billDate}</td>
                          <td>{bill.dueDate}</td>
                          <td>{formatCurrency(bill.grandTotal, bill.currencyCode)}</td>
                          <td style={{ fontWeight: 600 }}>
                            {formatCurrency(bill.outstandingAmount, bill.currencyCode)}
                          </td>
                          <td style={{ width: 150 }}>
                            <input
                              type="number"
                              step="0.01"
                              min="0"
                              max={bill.outstandingAmount}
                              aria-label={`Allocate for ${bill.billNumber}`}
                              placeholder="0.00"
                              value={allocationInputs[bill.id] ?? ''}
                              onChange={(e) =>
                                setAllocationInputs((prev) => ({
                                  ...prev,
                                  [bill.id]: e.target.value
                                }))
                              }
                              style={inputStyle}
                            />
                          </td>
                          <td>
                            <button
                              type="button"
                              className="btn"
                              onClick={() => handleFillBill(bill.id, bill.outstandingAmount)}
                            >
                              Fill
                            </button>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </div>
          )}

          <div
            style={{
              display: 'flex',
              justifyContent: 'space-between',
              alignItems: 'center',
              flexWrap: 'wrap',
              gap: 12,
              padding: '10px 14px',
              background: 'var(--color-surface-muted)',
              borderRadius: 'var(--radius-sm)'
            }}
          >
            <div style={{ display: 'flex', gap: 20, flexWrap: 'wrap', fontSize: 14 }}>
              <div>
                <span style={{ color: 'var(--color-text-muted)' }}>Payment Amount: </span>
                <strong>{formatCurrency(parsedAmount, selectedSupplier?.currencyCode)}</strong>
              </div>
              <div>
                <span style={{ color: 'var(--color-text-muted)' }}>Total Allocated: </span>
                <strong>{formatCurrency(totalAllocated, selectedSupplier?.currencyCode)}</strong>
              </div>
              <div>
                <span style={{ color: 'var(--color-text-muted)' }}>Unapplied Credit: </span>
                <strong
                  style={{
                    color: unappliedAmount < 0 ? 'var(--color-danger)' : 'inherit'
                  }}
                >
                  {formatCurrency(unappliedAmount, selectedSupplier?.currencyCode)}
                </strong>
              </div>
            </div>

            <div style={{ display: 'flex', gap: 8 }}>
              <button
                type="button"
                className="btn"
                onClick={resetForm}
                disabled={createMutation.isPending}
              >
                Reset
              </button>
              <button
                type="submit"
                className="btn btn-primary"
                disabled={createMutation.isPending}
              >
                {createMutation.isPending ? 'Saving...' : 'Create Draft Payment'}
              </button>
            </div>
          </div>
        </form>
      )}

      <div className="card" style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
        <div
          style={{
            display: 'grid',
            gridTemplateColumns: 'repeat(auto-fit, minmax(190px, 1fr))',
            gap: 10
          }}
        >
          <input
            type="search"
            placeholder="Search payment #, reference..."
            aria-label="Search payments"
            value={search}
            onChange={(e) => {
              setSearch(e.target.value);
              setPage(1);
            }}
            style={inputStyle}
          />

          <select
            aria-label="Filter by supplier"
            value={supplierFilter}
            onChange={(e) => {
              setSupplierFilter(e.target.value);
              setPage(1);
            }}
            style={inputStyle}
          >
            <option value="">All Suppliers</option>
            {suppliers.map((s) => (
              <option key={s.id} value={s.id}>
                {s.name}
              </option>
            ))}
          </select>

          <select
            aria-label="Filter by status"
            value={statusFilter}
            onChange={(e) => {
              setStatusFilter(e.target.value);
              setPage(1);
            }}
            style={inputStyle}
          >
            <option value="">All Statuses</option>
            <option value="Draft">Draft</option>
            <option value="Posted">Posted</option>
            <option value="Reversed">Reversed</option>
            <option value="Cancelled">Cancelled</option>
          </select>
        </div>

        {paymentsQuery.isLoading ? (
          <LoadingState label="Loading supplier payments..." />
        ) : paymentsQuery.isError ? (
          <ErrorState
            message={getErrorMessage(paymentsQuery.error)}
            onRetry={() => paymentsQuery.refetch()}
          />
        ) : payments.length === 0 ? (
          <EmptyState
            title="No supplier payments found"
            description="Adjust your filters or record a new supplier payment."
          />
        ) : (
          <>
            <div style={{ overflowX: 'auto' }}>
              <table className="table">
                <thead>
                  <tr>
                    <th>Payment #</th>
                    <th>Supplier</th>
                    <th>Date</th>
                    <th>Method</th>
                    <th>Amount</th>
                    <th>Allocated</th>
                    <th>Unapplied</th>
                    <th>Status</th>
                    <th>Journal #</th>
                    <th>Created</th>
                  </tr>
                </thead>
                <tbody>
                  {payments.map((payment) => {
                    const normalizedStatus = normalizeSupplierPaymentStatus(payment.status);
                    return (
                      <tr key={payment.id}>
                        <td style={{ fontFamily: 'var(--font-mono)', fontWeight: 600 }}>
                          <Link to={`/purchasing/payments/${payment.id}`}>
                            {payment.paymentNumber}
                          </Link>
                        </td>
                        <td>{payment.supplierNameSnapshot}</td>
                        <td>{payment.paymentDate}</td>
                        <td>{payment.paymentMethod}</td>
                        <td>{formatCurrency(payment.amount, payment.currencyCode)}</td>
                        <td>{formatCurrency(payment.allocatedAmount, payment.currencyCode)}</td>
                        <td>{formatCurrency(payment.unallocatedAmount, payment.currencyCode)}</td>
                        <td>
                          <DocumentStatusBadge status={normalizedStatus} />
                        </td>
                        <td style={{ fontFamily: 'var(--font-mono)' }}>
                          {payment.postedJournalId ? (
                            <Link to={`/accounting/journals/${payment.postedJournalId}`}>
                              {payment.postedJournalNumber || 'View Journal'}
                            </Link>
                          ) : (
                            '-'
                          )}
                        </td>
                        <td style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                          {formatDateTime(payment.createdAtUtc)}
                        </td>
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
                gap: 12,
                flexWrap: 'wrap'
              }}
            >
              <span style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>
                Showing page {page} of {totalPages} ({totalCount} total)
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
          </>
        )}
      </div>
    </div>
  );
}
