import React, { useMemo, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import {
  computeAllocationSummary,
  computeRemainingAllocatable,
  CustomerPaymentAllocationRequest,
  generateIdempotencyKey,
  normalizeCustomerPaymentStatus,
  validateCustomerPaymentAllocations
} from '../../../api/customerPaymentsApi';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { usePermission } from '../../../auth/usePermission';
import { ConfirmBanner } from '../../../components/ConfirmBanner';
import { EmptyState } from '../../../components/EmptyState';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import { DocumentStatusBadge } from '../../../components/documents/DocumentStatusBadge';
import {
  DocumentTransitionAction,
  DocumentTransitionBar
} from '../../../components/documents/DocumentTransitionBar';
import { formatCurrency, formatDateTime } from '../../inventory/inventoryFormatters';
import {
  useAllocateCustomerPaymentMutation,
  useCancelCustomerPaymentMutation,
  useCustomerOutstandingInvoicesQuery,
  useCustomerPaymentDetailQuery,
  usePostCustomerPaymentMutation,
  useReverseCustomerPaymentMutation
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

function formatDate(value: string): string {
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? value : date.toLocaleDateString();
}

export function CustomerPaymentDetailPage() {
  const { id } = useParams<{ id: string }>();
  const { hasPermission } = usePermission();

  const canManage = hasPermission('sales.payments.manage');
  const canPost = hasPermission('sales.payments.post');

  const paymentQuery = useCustomerPaymentDetailQuery(id);
  const allocateMutation = useAllocateCustomerPaymentMutation();
  const postMutation = usePostCustomerPaymentMutation();
  const cancelMutation = useCancelCustomerPaymentMutation();
  const reverseMutation = useReverseCustomerPaymentMutation();

  const [actionError, setActionError] = useState<string | null>(null);
  const [actionSuccess, setActionSuccess] = useState<string | null>(null);
  const [reverseOpen, setReverseOpen] = useState(false);
  const [reversalReason, setReversalReason] = useState('');
  const [reversalDate, setReversalDate] = useState('');
  const [allocationInputs, setAllocationInputs] = useState<Record<string, string>>({});

  const postIdempotencyKeyRef = useRef<string | null>(null);

  const payment = paymentQuery.data;
  const statusKey = payment ? normalizeCustomerPaymentStatus(payment.status) : '';
  const isDraft = statusKey === 'draft';
  const isPosted = statusKey === 'posted';
  const canAllocateMore =
    Boolean(payment) &&
    canManage &&
    (isDraft || isPosted) &&
    (payment?.unallocatedAmount ?? 0) > 0;

  const openInvoicesQuery = useCustomerOutstandingInvoicesQuery(
    payment?.customerId,
    canAllocateMore
  );
  const openInvoices = openInvoicesQuery.data ?? [];

  const remainingAllocationSummary = useMemo(() => {
    const items = openInvoices.map((inv) => ({
      allocatedAmount: Number.parseFloat(allocationInputs[inv.id] ?? '0') || 0
    }));
    return computeAllocationSummary(payment?.unallocatedAmount ?? 0, items);
  }, [openInvoices, allocationInputs, payment?.unallocatedAmount]);

  if (paymentQuery.isLoading) {
    return <LoadingState label="Loading customer payment..." />;
  }

  if (paymentQuery.isError || !payment) {
    return (
      <ErrorState
        message={
          paymentQuery.error ? getErrorMessage(paymentQuery.error) : 'Customer payment not found.'
        }
        onRetry={() => paymentQuery.refetch()}
      />
    );
  }

  const handlePost = async () => {
    setActionError(null);
    setActionSuccess(null);

    if (!postIdempotencyKeyRef.current) {
      postIdempotencyKeyRef.current = generateIdempotencyKey();
    }

    try {
      const updated = await postMutation.mutateAsync({
        id: payment.id,
        idempotencyKey: postIdempotencyKeyRef.current
      });
      postIdempotencyKeyRef.current = null;
      setActionSuccess(`Payment ${updated.paymentNumber} posted to General Ledger.`);
    } catch (error) {
      setActionError(getErrorMessage(error));
    }
  };

  const handleCancel = async () => {
    setActionError(null);
    setActionSuccess(null);
    try {
      const updated = await cancelMutation.mutateAsync(payment.id);
      setActionSuccess(`Payment ${updated.paymentNumber} cancelled.`);
    } catch (error) {
      setActionError(getErrorMessage(error));
    }
  };

  const handleReverseSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setActionError(null);
    setActionSuccess(null);

    const trimmedReason = reversalReason.trim();
    if (!trimmedReason) {
      setActionError('Reversal reason is required.');
      return;
    }

    if (!window.confirm(`Reverse posted payment ${payment.paymentNumber}?`)) {
      return;
    }

    try {
      const updated = await reverseMutation.mutateAsync({
        id: payment.id,
        req: {
          reason: trimmedReason,
          reversalDate: reversalDate || undefined
        }
      });
      setReverseOpen(false);
      setReversalReason('');
      setReversalDate('');
      setActionSuccess(`Payment ${updated.paymentNumber} reversed.`);
    } catch (error) {
      setActionError(getErrorMessage(error));
    }
  };

  const handleAutoFillRemaining = () => {
    setActionError(null);
    let budget = payment.unallocatedAmount;
    const nextInputs: Record<string, string> = {};
    for (const inv of openInvoices) {
      const alloc = computeRemainingAllocatable(budget, inv.outstandingAmount);
      nextInputs[inv.id] = alloc > 0 ? String(alloc) : '0';
      budget = Math.max(0, Math.round((budget - alloc) * 10000) / 10000);
    }
    setAllocationInputs(nextInputs);
  };

  const handleAllocateSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setActionError(null);
    setActionSuccess(null);

    const validationItems = openInvoices.map((inv) => ({
      salesInvoiceId: inv.id,
      invoiceNumber: inv.invoiceNumber,
      allocatedAmount: Number.parseFloat(allocationInputs[inv.id] ?? '0') || 0,
      outstandingAmount: inv.outstandingAmount
    }));

    const validationError = validateCustomerPaymentAllocations(
      payment.unallocatedAmount,
      validationItems
    );
    if (validationError) {
      setActionError(validationError);
      return;
    }

    const allocations: CustomerPaymentAllocationRequest[] = validationItems
      .filter((item) => item.allocatedAmount > 0)
      .map((item) => ({
        salesInvoiceId: item.salesInvoiceId,
        allocatedAmount: item.allocatedAmount
      }));

    if (allocations.length === 0) {
      setActionError('Enter at least one positive allocation amount.');
      return;
    }

    try {
      const updated = await allocateMutation.mutateAsync({
        id: payment.id,
        req: { allocations }
      });
      setAllocationInputs({});
      setActionSuccess(`Allocations applied to payment ${updated.paymentNumber}.`);
    } catch (error) {
      setActionError(getErrorMessage(error));
    }
  };

  const transitionActions: DocumentTransitionAction[] = [];

  if (isDraft && canPost) {
    transitionActions.push({
      label: postMutation.isPending ? 'Posting...' : 'Post Payment',
      variant: 'primary',
      disabled: postMutation.isPending,
      confirmMessage: `Post customer payment ${payment.paymentNumber} to General Ledger?`,
      onClick: () => {
        void handlePost();
      }
    });
  }

  if (isDraft && canManage) {
    transitionActions.push({
      label: cancelMutation.isPending ? 'Cancelling...' : 'Cancel Payment',
      disabled: cancelMutation.isPending,
      confirmMessage: `Cancel draft payment ${payment.paymentNumber}?`,
      onClick: () => {
        void handleCancel();
      }
    });
  }

  if (isPosted && canPost) {
    transitionActions.push({
      label: reverseOpen ? 'Close Reverse Panel' : 'Reverse Payment',
      disabled: reverseMutation.isPending,
      onClick: () => {
        setActionError(null);
        setReverseOpen((v) => !v);
      }
    });
  }

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <div style={{ display: 'flex', alignItems: 'center', gap: 12 }}>
        <Link to="/sales/payments" style={{ fontSize: 13 }}>
          ← Back to Customer Payments
        </Link>
      </div>

      <PageHeader
        title={`Payment ${payment.paymentNumber}`}
        subtitle={`Customer: ${payment.customerName}`}
        actions={<DocumentTransitionBar actions={transitionActions} />}
      />

      {actionError && (
        <div
          role="alert"
          style={{
            padding: '10px 12px',
            borderRadius: 'var(--radius-sm)',
            background: 'var(--color-danger-soft)',
            color: 'var(--color-danger)'
          }}
        >
          {actionError}
        </div>
      )}

      {actionSuccess && (
        <ConfirmBanner title={actionSuccess} onDismiss={() => setActionSuccess(null)}>
          {payment.postedJournalId && (
            <Link to={`/accounting/journals/${payment.postedJournalId}`}>
              View Posted Journal Entry →
            </Link>
          )}
        </ConfirmBanner>
      )}

      {reverseOpen && isPosted && canPost && (
        <form
          className="card"
          onSubmit={handleReverseSubmit}
          style={{ display: 'flex', flexDirection: 'column', gap: 12 }}
        >
          <h3 style={{ margin: 0, fontSize: 16 }}>Reverse Posted Payment</h3>
          <div
            style={{
              display: 'grid',
              gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))',
              gap: 12
            }}
          >
            <div>
              <label htmlFor="cp-reversal-reason" style={labelStyle}>
                Reversal Reason *
              </label>
              <input
                id="cp-reversal-reason"
                type="text"
                style={inputStyle}
                value={reversalReason}
                onChange={(e) => setReversalReason(e.target.value)}
                placeholder="e.g. Returned check / NSF"
                required
              />
            </div>
            <div>
              <label htmlFor="cp-reversal-date" style={labelStyle}>
                Reversal Date (optional)
              </label>
              <input
                id="cp-reversal-date"
                type="date"
                style={inputStyle}
                value={reversalDate}
                onChange={(e) => setReversalDate(e.target.value)}
              />
            </div>
          </div>
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
            <button
              type="button"
              className="btn"
              onClick={() => setReverseOpen(false)}
            >
              Cancel
            </button>
            <button
              type="submit"
              className="btn btn-primary"
              disabled={reverseMutation.isPending}
            >
              {reverseMutation.isPending ? 'Reversing...' : 'Confirm Reversal'}
            </button>
          </div>
        </form>
      )}

      <div
        className="card"
        style={{
          display: 'grid',
          gridTemplateColumns: 'repeat(auto-fit, minmax(180px, 1fr))',
          gap: 14
        }}
      >
        <div>
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Status</div>
          <div style={{ marginTop: 4 }}>
            <DocumentStatusBadge status={String(payment.status)} />
          </div>
        </div>
        <div>
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Customer</div>
          <div style={{ fontWeight: 600 }}>{payment.customerName}</div>
        </div>
        <div>
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Payment Date</div>
          <div>{formatDate(payment.paymentDate)}</div>
        </div>
        <div>
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Method</div>
          <div>{payment.paymentMethod}</div>
        </div>
        <div>
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Reference #</div>
          <div>{payment.referenceNumber || '-'}</div>
        </div>
        <div>
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Cash / Bank Account</div>
          <div>{payment.cashOrBankAccountCode}</div>
        </div>
        <div>
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Receivable Account</div>
          <div>{payment.receivableAccountCode || 'Default AR'}</div>
        </div>
        <div>
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Payment Amount</div>
          <div style={{ fontWeight: 700 }}>
            {formatCurrency(payment.amount, payment.currencyCode)}
          </div>
        </div>
        <div>
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Allocated</div>
          <div style={{ fontWeight: 600 }}>
            {formatCurrency(payment.allocatedAmount, payment.currencyCode)}
          </div>
        </div>
        <div>
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Unapplied Credit</div>
          <div style={{ fontWeight: 600 }}>
            {formatCurrency(payment.unallocatedAmount, payment.currencyCode)}
          </div>
        </div>
        <div>
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Posted Journal</div>
          <div>
            {payment.postedJournalId ? (
              <Link to={`/accounting/journals/${payment.postedJournalId}`}>
                {payment.postedJournalNumber ?? 'View Journal'}
              </Link>
            ) : (
              '-'
            )}
          </div>
        </div>
        {payment.reversedJournalId && (
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Reversed Journal</div>
            <div>
              <Link to={`/accounting/journals/${payment.reversedJournalId}`}>
                View Reversal Journal
              </Link>
            </div>
          </div>
        )}
        <div>
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Created</div>
          <div>{formatDateTime(payment.createdAtUtc)}</div>
        </div>
        {payment.postedAtUtc && (
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Posted At</div>
            <div>{formatDateTime(payment.postedAtUtc)}</div>
          </div>
        )}
        {payment.reversedAtUtc && (
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Reversed At</div>
            <div>{formatDateTime(payment.reversedAtUtc)}</div>
          </div>
        )}
        {payment.cancelledAtUtc && (
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Cancelled At</div>
            <div>{formatDateTime(payment.cancelledAtUtc)}</div>
          </div>
        )}
      </div>

      {(payment.notes || payment.reversalReason) && (
        <div className="card" style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
          {payment.notes && (
            <div>
              <strong>Notes: </strong>
              <span>{payment.notes}</span>
            </div>
          )}
          {payment.reversalReason && (
            <div style={{ color: 'var(--color-warning)' }}>
              <strong>Reversal Reason: </strong>
              <span>{payment.reversalReason}</span>
            </div>
          )}
        </div>
      )}

      <div className="card" style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
        <h2 style={{ margin: 0, fontSize: 17 }}>Invoice Allocations</h2>
        {payment.allocations.length === 0 ? (
          <EmptyState
            title="No invoice allocations"
            description="This payment currently has no invoice allocations."
          />
        ) : (
          <div style={{ overflowX: 'auto' }}>
            <table className="table">
              <thead>
                <tr>
                  <th>Invoice #</th>
                  <th style={{ textAlign: 'right' }}>Allocated Amount</th>
                </tr>
              </thead>
              <tbody>
                {payment.allocations.map((alloc) => (
                  <tr key={alloc.id}>
                    <td>
                      <Link to={`/sales/invoices/${alloc.salesInvoiceId}`}>
                        {alloc.invoiceNumber}
                      </Link>
                    </td>
                    <td style={{ textAlign: 'right', fontWeight: 600 }}>
                      {formatCurrency(alloc.allocatedAmount, payment.currencyCode)}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      <PermissionGate permission="sales.payments.manage">
        {(isDraft || isPosted) && payment.unallocatedAmount > 0 && (
          <form
            className="card"
            onSubmit={handleAllocateSubmit}
            style={{ display: 'flex', flexDirection: 'column', gap: 12 }}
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
              <div>
                <h2 style={{ margin: 0, fontSize: 17 }}>Allocate Remaining Unapplied Credit</h2>
                <div style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>
                  Available unapplied credit:{' '}
                  <strong>{formatCurrency(payment.unallocatedAmount, payment.currencyCode)}</strong>
                </div>
              </div>
              <div style={{ display: 'flex', gap: 8 }}>
                <button
                  type="button"
                  className="btn"
                  disabled={openInvoices.length === 0}
                  onClick={handleAutoFillRemaining}
                >
                  Auto-fill Remaining
                </button>
                <button
                  type="button"
                  className="btn"
                  disabled={openInvoices.length === 0}
                  onClick={() => setAllocationInputs({})}
                >
                  Clear
                </button>
              </div>
            </div>

            {openInvoicesQuery.isLoading ? (
              <LoadingState label="Loading open invoices..." />
            ) : openInvoicesQuery.isError ? (
              <ErrorState
                message={getErrorMessage(openInvoicesQuery.error)}
                onRetry={() => openInvoicesQuery.refetch()}
              />
            ) : openInvoices.length === 0 ? (
              <div style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>
                No outstanding posted invoices available for this customer.
              </div>
            ) : (
              <>
                <div style={{ overflowX: 'auto' }}>
                  <table className="table">
                    <thead>
                      <tr>
                        <th>Invoice #</th>
                        <th>Due Date</th>
                        <th>Status</th>
                        <th style={{ textAlign: 'right' }}>Outstanding</th>
                        <th style={{ textAlign: 'right', width: 160 }}>Allocate</th>
                      </tr>
                    </thead>
                    <tbody>
                      {openInvoices.map((inv) => (
                        <tr key={inv.id}>
                          <td>
                            <Link to={`/sales/invoices/${inv.id}`}>{inv.invoiceNumber}</Link>
                          </td>
                          <td>{formatDate(inv.dueDate)}</td>
                          <td>
                            <DocumentStatusBadge status={String(inv.status)} />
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
                              aria-label={`Allocate remaining to ${inv.invoiceNumber}`}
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

                <div
                  style={{
                    display: 'flex',
                    justifyContent: 'space-between',
                    alignItems: 'center',
                    flexWrap: 'wrap',
                    gap: 12
                  }}
                >
                  <div style={{ fontSize: 13 }}>
                    New Allocations:{' '}
                    <strong>
                      {formatCurrency(remainingAllocationSummary.totalAllocated, payment.currencyCode)}
                    </strong>{' '}
                    · Remaining Unapplied:{' '}
                    <strong>
                      {formatCurrency(
                        remainingAllocationSummary.unappliedAmount,
                        payment.currencyCode
                      )}
                    </strong>
                  </div>
                  <button
                    type="submit"
                    className="btn btn-primary"
                    disabled={allocateMutation.isPending}
                  >
                    {allocateMutation.isPending ? 'Allocating...' : 'Apply Allocations'}
                  </button>
                </div>
              </>
            )}
          </form>
        )}
      </PermissionGate>
    </div>
  );
}
