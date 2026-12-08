import React, { useEffect, useMemo, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import {
  computeAllocationSummary,
  computeRemainingAllocatable,
  CustomerPaymentAllocationRequest,
  generateIdempotencyKey,
  validateCustomerPaymentAllocations
} from '../../../api/customerPaymentsApi';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { ConfirmBanner } from '../../../components/ConfirmBanner';
import { EmptyState } from '../../../components/EmptyState';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import { DocumentStatusBadge } from '../../../components/documents/DocumentStatusBadge';
import { formatCurrency, formatDateTime } from '../../inventory/inventoryFormatters';
import { useCustomersQuery } from '../hooks/useSales';
import {
  useCashBankAssetAccountsQuery,
  useCreateCustomerPaymentMutation,
  useCustomerOutstandingInvoicesQuery,
  useCustomerPaymentsQuery
} from '../hooks/useCustomerPayments';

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

function formatDate(value: string): string {
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? value : date.toLocaleDateString();
}

export function CustomerPaymentsPage() {
  const [customerFilter, setCustomerFilter] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const pageSize = 20;

  const [showCreateForm, setShowCreateForm] = useState(false);
  const [customerId, setCustomerId] = useState('');
  const [paymentDate, setPaymentDate] = useState(todayIso);
  const [paymentMethod, setPaymentMethod] = useState('BankTransfer');
  const [currencyCode, setCurrencyCode] = useState('USD');
  const [amountInput, setAmountInput] = useState('');
  const [cashOrBankAccountCode, setCashOrBankAccountCode] = useState('');
  const [receivableAccountCode, setReceivableAccountCode] = useState('');
  const [referenceNumber, setReferenceNumber] = useState('');
  const [notes, setNotes] = useState('');
  const [allocationInputs, setAllocationInputs] = useState<Record<string, string>>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [createdBanner, setCreatedBanner] = useState<{ id: string; paymentNumber: string } | null>(
    null
  );

  const idempotencyKeyRef = useRef<string | null>(null);

  const paymentsQuery = useCustomerPaymentsQuery({
    customerId: customerFilter || undefined,
    status: statusFilter || undefined,
    search: search.trim() || undefined,
    page,
    pageSize
  });

  const customersQuery = useCustomersQuery({ isActive: true, page: 1, pageSize: 200 });
  const openInvoicesQuery = useCustomerOutstandingInvoicesQuery(
    customerId || undefined,
    showCreateForm && Boolean(customerId)
  );
  const cashBankAccountsQuery = useCashBankAssetAccountsQuery(showCreateForm);
  const createMutation = useCreateCustomerPaymentMutation();

  const customers = customersQuery.data?.items ?? [];
  const openInvoices = openInvoicesQuery.data ?? [];
  const assetAccounts = cashBankAccountsQuery.data ?? [];

  useEffect(() => {
    if (!cashOrBankAccountCode && assetAccounts.length > 0) {
      const preferred =
        assetAccounts.find(
          (a) =>
            a.name.toLowerCase().includes('cash') || a.name.toLowerCase().includes('bank')
        ) ?? assetAccounts[0];
      if (preferred) {
        setCashOrBankAccountCode(preferred.code);
      }
    }
  }, [assetAccounts, cashOrBankAccountCode]);

  useEffect(() => {
    setAllocationInputs({});
  }, [customerId]);

  const parsedPaymentAmount = useMemo(() => {
    const num = Number.parseFloat(amountInput);
    return Number.isFinite(num) && num > 0 ? num : 0;
  }, [amountInput]);

  const allocationSummary = useMemo(() => {
    const items = openInvoices.map((inv) => ({
      allocatedAmount: Number.parseFloat(allocationInputs[inv.id] ?? '0') || 0
    }));
    return computeAllocationSummary(parsedPaymentAmount, items);
  }, [openInvoices, allocationInputs, parsedPaymentAmount]);

  const handleAutoFillFull = () => {
    setFormError(null);
    if (openInvoices.length === 0) return;

    const totalOutstanding = openInvoices.reduce(
      (sum, inv) => sum + (Number.isFinite(inv.outstandingAmount) ? inv.outstandingAmount : 0),
      0
    );

    let budget = parsedPaymentAmount > 0 ? parsedPaymentAmount : totalOutstanding;
    if (parsedPaymentAmount <= 0 && totalOutstanding > 0) {
      setAmountInput(String(Math.round(totalOutstanding * 10000) / 10000));
    }

    const nextInputs: Record<string, string> = {};
    for (const inv of openInvoices) {
      const alloc = computeRemainingAllocatable(budget, inv.outstandingAmount);
      nextInputs[inv.id] = alloc > 0 ? String(alloc) : '0';
      budget = Math.max(0, Math.round((budget - alloc) * 10000) / 10000);
    }
    setAllocationInputs(nextInputs);
  };

  const handleClearAllocations = () => {
    setFormError(null);
    setAllocationInputs({});
  };

  const resetForm = () => {
    setCustomerId('');
    setPaymentDate(todayIso());
    setPaymentMethod('BankTransfer');
    setCurrencyCode('USD');
    setAmountInput('');
    setReceivableAccountCode('');
    setReferenceNumber('');
    setNotes('');
    setAllocationInputs({});
    setFormError(null);
    idempotencyKeyRef.current = null;
  };

  const handleCreateSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setFormError(null);

    if (!customerId) {
      setFormError('Please select a customer.');
      return;
    }
    if (!paymentDate) {
      setFormError('Payment date is required.');
      return;
    }
    if (!cashOrBankAccountCode) {
      setFormError('Please select a Cash / Bank asset account.');
      return;
    }

    const amount = Number.parseFloat(amountInput);
    if (!Number.isFinite(amount) || amount <= 0) {
      setFormError('Payment amount must be greater than zero.');
      return;
    }

    const validationItems = openInvoices.map((inv) => ({
      salesInvoiceId: inv.id,
      invoiceNumber: inv.invoiceNumber,
      allocatedAmount: Number.parseFloat(allocationInputs[inv.id] ?? '0') || 0,
      outstandingAmount: inv.outstandingAmount
    }));

    const allocationError = validateCustomerPaymentAllocations(amount, validationItems);
    if (allocationError) {
      setFormError(allocationError);
      return;
    }

    const allocations: CustomerPaymentAllocationRequest[] = validationItems
      .filter((item) => item.allocatedAmount > 0)
      .map((item) => ({
        salesInvoiceId: item.salesInvoiceId,
        allocatedAmount: item.allocatedAmount
      }));

    if (!idempotencyKeyRef.current) {
      idempotencyKeyRef.current = generateIdempotencyKey();
    }

    try {
      const created = await createMutation.mutateAsync({
        req: {
          customerId,
          paymentDate,
          currencyCode: currencyCode.trim() || undefined,
          paymentMethod,
          referenceNumber: referenceNumber.trim() || null,
          notes: notes.trim() || null,
          amount,
          cashOrBankAccountCode,
          receivableAccountCode: receivableAccountCode.trim() || null,
          allocations: allocations.length > 0 ? allocations : undefined
        },
        idempotencyKey: idempotencyKeyRef.current
      });

      idempotencyKeyRef.current = null;
      setCreatedBanner({ id: created.id, paymentNumber: created.paymentNumber });
      resetForm();
      setShowCreateForm(false);
    } catch (error) {
      setFormError(getErrorMessage(error));
    }
  };

  const totalCount = paymentsQuery.data?.totalCount ?? 0;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));
  const payments = paymentsQuery.data?.items ?? [];

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader
        title="Customer Payments"
        subtitle="Record customer payment receipts, allocate to open invoices, and track unapplied credits."
        actions={
          <PermissionGate permission="sales.payments.manage">
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => {
                setFormError(null);
                setShowCreateForm((v) => !v);
              }}
            >
              {showCreateForm ? 'Close Form' : '+ Record Payment'}
            </button>
          </PermissionGate>
        }
      />

      {createdBanner && (
        <ConfirmBanner
          title={`Customer payment ${createdBanner.paymentNumber} created.`}
          onDismiss={() => setCreatedBanner(null)}
        >
          <Link to={`/sales/payments/${createdBanner.id}`}>
            View Payment {createdBanner.paymentNumber} →
          </Link>
        </ConfirmBanner>
      )}

      <PermissionGate permission="sales.payments.manage">
        {showCreateForm && (
          <form
            className="card"
            onSubmit={handleCreateSubmit}
            style={{ display: 'flex', flexDirection: 'column', gap: 16 }}
          >
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
              <h2 style={{ margin: 0, fontSize: 18 }}>New Customer Payment Receipt</h2>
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
            </div>

            {formError && (
              <div
                role="alert"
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
                gridTemplateColumns: 'repeat(auto-fit, minmax(210px, 1fr))',
                gap: 12
              }}
            >
              <div>
                <label htmlFor="cp-customer" style={labelStyle}>
                  Customer *
                </label>
                <select
                  id="cp-customer"
                  style={inputStyle}
                  value={customerId}
                  onChange={(e) => setCustomerId(e.target.value)}
                  required
                >
                  <option value="">Select customer...</option>
                  {customers.map((c) => (
                    <option key={c.id} value={c.id}>
                      {c.code} — {c.name}
                    </option>
                  ))}
                </select>
              </div>

              <div>
                <label htmlFor="cp-date" style={labelStyle}>
                  Payment Date *
                </label>
                <input
                  id="cp-date"
                  type="date"
                  style={inputStyle}
                  value={paymentDate}
                  onChange={(e) => setPaymentDate(e.target.value)}
                  required
                />
              </div>

              <div>
                <label htmlFor="cp-method" style={labelStyle}>
                  Payment Method *
                </label>
                <select
                  id="cp-method"
                  style={inputStyle}
                  value={paymentMethod}
                  onChange={(e) => setPaymentMethod(e.target.value)}
                >
                  <option value="BankTransfer">Bank Transfer</option>
                  <option value="Cash">Cash</option>
                  <option value="Check">Check</option>
                  <option value="Card">Card</option>
                  <option value="Other">Other</option>
                </select>
              </div>

              <div>
                <label htmlFor="cp-cash-account" style={labelStyle}>
                  Cash / Bank Account *
                </label>
                <select
                  id="cp-cash-account"
                  style={inputStyle}
                  value={cashOrBankAccountCode}
                  onChange={(e) => setCashOrBankAccountCode(e.target.value)}
                  required
                >
                  <option value="">Select asset account...</option>
                  {assetAccounts.map((acc) => (
                    <option key={acc.id} value={acc.code}>
                      {acc.code} — {acc.name}
                    </option>
                  ))}
                </select>
              </div>

              <div>
                <label htmlFor="cp-amount" style={labelStyle}>
                  Payment Amount *
                </label>
                <input
                  id="cp-amount"
                  type="number"
                  step="0.01"
                  min="0.01"
                  style={inputStyle}
                  value={amountInput}
                  onChange={(e) => setAmountInput(e.target.value)}
                  placeholder="0.00"
                  required
                />
              </div>

              <div>
                <label htmlFor="cp-currency" style={labelStyle}>
                  Currency
                </label>
                <input
                  id="cp-currency"
                  type="text"
                  maxLength={10}
                  style={inputStyle}
                  value={currencyCode}
                  onChange={(e) => setCurrencyCode(e.target.value)}
                  placeholder="USD"
                />
              </div>

              <div>
                <label htmlFor="cp-reference" style={labelStyle}>
                  Reference Number
                </label>
                <input
                  id="cp-reference"
                  type="text"
                  style={inputStyle}
                  value={referenceNumber}
                  onChange={(e) => setReferenceNumber(e.target.value)}
                  placeholder="e.g. WIRE-2026-001"
                />
              </div>

              <div>
                <label htmlFor="cp-ar-account" style={labelStyle}>
                  Receivable Account Override
                </label>
                <input
                  id="cp-ar-account"
                  type="text"
                  style={inputStyle}
                  value={receivableAccountCode}
                  onChange={(e) => setReceivableAccountCode(e.target.value)}
                  placeholder="Optional (default AR)"
                />
              </div>
            </div>

            <div>
              <label htmlFor="cp-notes" style={labelStyle}>
                Notes
              </label>
              <input
                id="cp-notes"
                type="text"
                style={inputStyle}
                value={notes}
                onChange={(e) => setNotes(e.target.value)}
                placeholder="Optional payment memo..."
              />
            </div>

            <div
              style={{
                borderTop: '1px solid var(--color-border)',
                paddingTop: 12,
                display: 'flex',
                flexDirection: 'column',
                gap: 10
              }}
            >
              <div
                style={{
                  display: 'flex',
                  justifyContent: 'space-between',
                  alignItems: 'center',
                  flexWrap: 'wrap',
                  gap: 8
                }}
              >
                <h3 style={{ margin: 0, fontSize: 15 }}>Invoice Allocations</h3>
                <div style={{ display: 'flex', gap: 8 }}>
                  <button
                    type="button"
                    className="btn"
                    disabled={openInvoices.length === 0}
                    onClick={handleAutoFillFull}
                  >
                    Auto-fill Full
                  </button>
                  <button
                    type="button"
                    className="btn"
                    disabled={openInvoices.length === 0}
                    onClick={handleClearAllocations}
                  >
                    Clear
                  </button>
                </div>
              </div>

              {!customerId ? (
                <div style={{ color: 'var(--color-text-muted)', fontSize: 13 }}>
                  Select a customer to load their open posted invoices.
                </div>
              ) : openInvoicesQuery.isLoading ? (
                <LoadingState label="Loading customer open invoices..." />
              ) : openInvoicesQuery.isError ? (
                <ErrorState
                  message={getErrorMessage(openInvoicesQuery.error)}
                  onRetry={() => openInvoicesQuery.refetch()}
                />
              ) : openInvoices.length === 0 ? (
                <div style={{ color: 'var(--color-text-muted)', fontSize: 13 }}>
                  No outstanding posted invoices found for this customer. The full amount will be
                  recorded as unapplied credit.
                </div>
              ) : (
                <div style={{ overflowX: 'auto' }}>
                  <table className="table">
                    <thead>
                      <tr>
                        <th>Invoice #</th>
                        <th>Invoice Date</th>
                        <th>Due Date</th>
                        <th>Status</th>
                        <th style={{ textAlign: 'right' }}>Grand Total</th>
                        <th style={{ textAlign: 'right' }}>Outstanding</th>
                        <th style={{ textAlign: 'right', width: 160 }}>Allocate Amount</th>
                      </tr>
                    </thead>
                    <tbody>
                      {openInvoices.map((inv) => (
                        <tr key={inv.id}>
                          <td>
                            <Link to={`/sales/invoices/${inv.id}`}>{inv.invoiceNumber}</Link>
                          </td>
                          <td>{formatDate(inv.invoiceDate)}</td>
                          <td>{formatDate(inv.dueDate)}</td>
                          <td>
                            <DocumentStatusBadge status={String(inv.status)} />
                          </td>
                          <td style={{ textAlign: 'right' }}>
                            {formatCurrency(inv.grandTotal, inv.currencyCode)}
                          </td>
                          <td style={{ textAlign: 'right', fontWeight: 600 }}>
                            {formatCurrency(inv.outstandingAmount, inv.currencyCode)}
                          </td>
                          <td style={{ textAlign: 'right' }}>
                            <input
                              type="number"
                              step="0.01"
                              min="0"
                              max={inv.outstandingAmount}
                              aria-label={`Allocate amount for ${inv.invoiceNumber}`}
                              style={{ ...inputStyle, textAlign: 'right' }}
                              value={allocationInputs[inv.id] ?? ''}
                              onChange={(e) =>
                                setAllocationInputs((prev) => ({
                                  ...prev,
                                  [inv.id]: e.target.value
                                }))
                              }
                              placeholder="0.00"
                            />
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}

              <div
                style={{
                  display: 'flex',
                  justifyContent: 'flex-end',
                  gap: 24,
                  flexWrap: 'wrap',
                  padding: '10px 14px',
                  borderRadius: 'var(--radius-sm)',
                  background: 'var(--color-surface-muted)'
                }}
              >
                <div>
                  <span style={{ color: 'var(--color-text-muted)', fontSize: 12 }}>
                    Payment Amount:{' '}
                  </span>
                  <strong>{formatCurrency(allocationSummary.paymentAmount, currencyCode)}</strong>
                </div>
                <div>
                  <span style={{ color: 'var(--color-text-muted)', fontSize: 12 }}>
                    Total Allocated:{' '}
                  </span>
                  <strong>{formatCurrency(allocationSummary.totalAllocated, currencyCode)}</strong>
                </div>
                <div>
                  <span style={{ color: 'var(--color-text-muted)', fontSize: 12 }}>
                    Unapplied Credit:{' '}
                  </span>
                  <strong
                    style={{
                      color:
                        allocationSummary.unappliedAmount < 0
                          ? 'var(--color-danger)'
                          : 'var(--color-text)'
                    }}
                  >
                    {formatCurrency(allocationSummary.unappliedAmount, currencyCode)}
                  </strong>
                </div>
              </div>
            </div>

            <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
              <button
                type="submit"
                className="btn btn-primary"
                disabled={createMutation.isPending}
              >
                {createMutation.isPending ? 'Saving...' : 'Create Payment Receipt'}
              </button>
            </div>
          </form>
        )}
      </PermissionGate>

      <div
        className="card"
        style={{
          display: 'grid',
          gridTemplateColumns: 'repeat(auto-fit, minmax(180px, 1fr))',
          gap: 12,
          alignItems: 'end'
        }}
      >
        <div>
          <label htmlFor="cp-filter-search" style={labelStyle}>
            Search
          </label>
          <input
            id="cp-filter-search"
            type="text"
            style={inputStyle}
            value={search}
            onChange={(e) => {
              setSearch(e.target.value);
              setPage(1);
            }}
            placeholder="Payment #, reference, customer..."
          />
        </div>

        <div>
          <label htmlFor="cp-filter-status" style={labelStyle}>
            Status
          </label>
          <select
            id="cp-filter-status"
            style={inputStyle}
            value={statusFilter}
            onChange={(e) => {
              setStatusFilter(e.target.value);
              setPage(1);
            }}
          >
            <option value="">All Statuses</option>
            <option value="Draft">Draft</option>
            <option value="Posted">Posted</option>
            <option value="Reversed">Reversed</option>
            <option value="Cancelled">Cancelled</option>
          </select>
        </div>

        <div>
          <label htmlFor="cp-filter-customer" style={labelStyle}>
            Customer
          </label>
          <select
            id="cp-filter-customer"
            style={inputStyle}
            value={customerFilter}
            onChange={(e) => {
              setCustomerFilter(e.target.value);
              setPage(1);
            }}
          >
            <option value="">All Customers</option>
            {customers.map((c) => (
              <option key={c.id} value={c.id}>
                {c.name}
              </option>
            ))}
          </select>
        </div>

        {(search || statusFilter || customerFilter) && (
          <div>
            <button
              type="button"
              className="btn"
              onClick={() => {
                setSearch('');
                setStatusFilter('');
                setCustomerFilter('');
                setPage(1);
              }}
            >
              Reset Filters
            </button>
          </div>
        )}
      </div>

      {paymentsQuery.isLoading ? (
        <LoadingState label="Loading customer payments..." />
      ) : paymentsQuery.isError ? (
        <ErrorState
          message={getErrorMessage(paymentsQuery.error)}
          onRetry={() => paymentsQuery.refetch()}
        />
      ) : payments.length === 0 ? (
        <EmptyState
          title="No customer payments found"
          description="Record a customer payment receipt or adjust your search filters."
        />
      ) : (
        <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
          <div style={{ overflowX: 'auto' }}>
            <table className="table">
              <thead>
                <tr>
                  <th>Payment #</th>
                  <th>Customer</th>
                  <th>Date</th>
                  <th>Method</th>
                  <th style={{ textAlign: 'right' }}>Amount</th>
                  <th style={{ textAlign: 'right' }}>Allocated</th>
                  <th style={{ textAlign: 'right' }}>Unapplied</th>
                  <th>Status</th>
                  <th>Journal #</th>
                </tr>
              </thead>
              <tbody>
                {payments.map((p) => (
                  <tr key={p.id}>
                    <td>
                      <Link to={`/sales/payments/${p.id}`} style={{ fontWeight: 600 }}>
                        {p.paymentNumber}
                      </Link>
                    </td>
                    <td>{p.customerName}</td>
                    <td title={formatDateTime(p.createdAtUtc)}>{formatDate(p.paymentDate)}</td>
                    <td>{p.paymentMethod}</td>
                    <td style={{ textAlign: 'right' }}>
                      {formatCurrency(p.amount, p.currencyCode)}
                    </td>
                    <td style={{ textAlign: 'right' }}>
                      {formatCurrency(p.allocatedAmount, p.currencyCode)}
                    </td>
                    <td style={{ textAlign: 'right' }}>
                      {formatCurrency(p.unallocatedAmount, p.currencyCode)}
                    </td>
                    <td>
                      <DocumentStatusBadge status={String(p.status)} />
                    </td>
                    <td>
                      {p.postedJournalId ? (
                        <Link to={`/accounting/journals/${p.postedJournalId}`}>
                          {p.postedJournalNumber ?? 'View Journal'}
                        </Link>
                      ) : (
                        '-'
                      )}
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
              padding: '10px 14px',
              borderTop: '1px solid var(--color-border)'
            }}
          >
            <span style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>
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
                onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
              >
                Next
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
