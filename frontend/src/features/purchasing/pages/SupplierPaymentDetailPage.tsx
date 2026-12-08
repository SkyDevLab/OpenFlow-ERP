import React, { useMemo, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import {
  computeTotalAllocated,
  normalizeSupplierPaymentStatus,
  SupplierPaymentAllocationInput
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
  useAllocateSupplierPaymentMutation,
  useCancelSupplierPaymentMutation,
  usePostSupplierPaymentMutation,
  useReverseSupplierPaymentMutation,
  useSupplierPayableBillsQuery,
  useSupplierPaymentDetailQuery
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

function getErrorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    return error.detail || error.title || error.message;
  }
  if (error instanceof Error) {
    return error.message;
  }
  return 'An unexpected error occurred.';
}

export function SupplierPaymentDetailPage() {
  const { id } = useParams<{ id: string }>();
  const { hasPermission } = usePermission();

  const canManage = hasPermission('purchasing.payments.manage');
  const canPost = hasPermission('purchasing.payments.post');

  const paymentQuery = useSupplierPaymentDetailQuery(id);
  const allocateMutation = useAllocateSupplierPaymentMutation();
  const postMutation = usePostSupplierPaymentMutation();
  const cancelMutation = useCancelSupplierPaymentMutation();
  const reverseMutation = useReverseSupplierPaymentMutation();

  const [actionSuccess, setActionSuccess] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  const [allocationInputs, setAllocationInputs] = useState<Record<string, string>>({});
  const [reverseOpen, setReverseOpen] = useState(false);
  const [reverseReason, setReverseReason] = useState('');
  const [reversalDate, setReversalDate] = useState('');

  const postIdempotencyKeyRef = useRef<string>(crypto.randomUUID());

  const payment = paymentQuery.data;
  const status = payment ? normalizeSupplierPaymentStatus(payment.status) : 'Draft';

  const canShowAllocateForm =
    Boolean(payment) &&
    canManage &&
    (status === 'Draft' || status === 'Posted') &&
    (payment?.unallocatedAmount ?? 0) > 0;

  const payableBillsQuery = useSupplierPayableBillsQuery(
    payment?.supplierId,
    canShowAllocateForm
  );
  const payableBills = payableBillsQuery.data ?? [];

  const pendingAllocations: SupplierPaymentAllocationInput[] = useMemo(() => {
    const items: SupplierPaymentAllocationInput[] = [];
    for (const bill of payableBills) {
      const raw = allocationInputs[bill.id];
      if (!raw) continue;
      const val = Number(raw);
      if (Number.isFinite(val) && val > 0) {
        items.push({ purchaseBillId: bill.id, allocatedAmount: val });
      }
    }
    return items;
  }, [payableBills, allocationInputs]);

  const totalPendingAllocated = useMemo(
    () => computeTotalAllocated(pendingAllocations),
    [pendingAllocations]
  );

  const isMutating =
    allocateMutation.isPending ||
    postMutation.isPending ||
    cancelMutation.isPending ||
    reverseMutation.isPending;

  const handlePost = async () => {
    if (!payment) return;
    if (!window.confirm(`Post supplier payment ${payment.paymentNumber} to the general ledger?`)) {
      return;
    }
    setActionError(null);
    setActionSuccess(null);
    try {
      const updated = await postMutation.mutateAsync({
        id: payment.id,
        idempotencyKey: postIdempotencyKeyRef.current
      });
      postIdempotencyKeyRef.current = crypto.randomUUID();
      setActionSuccess(
        `Payment ${updated.paymentNumber} posted${updated.postedJournalNumber ? ` (Journal ${updated.postedJournalNumber})` : ''}.`
      );
    } catch (err) {
      setActionError(getErrorMessage(err));
    }
  };

  const handleCancel = async () => {
    if (!payment) return;
    if (!window.confirm(`Cancel draft supplier payment ${payment.paymentNumber}?`)) {
      return;
    }
    setActionError(null);
    setActionSuccess(null);
    try {
      const updated = await cancelMutation.mutateAsync(payment.id);
      setActionSuccess(`Payment ${updated.paymentNumber} cancelled.`);
    } catch (err) {
      setActionError(getErrorMessage(err));
    }
  };

  const handleReverseSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!payment) return;
    const trimmedReason = reverseReason.trim();
    if (!trimmedReason) {
      setActionError('Reversal reason is required.');
      return;
    }
    if (!window.confirm(`Reverse posted supplier payment ${payment.paymentNumber}?`)) {
      return;
    }
    setActionError(null);
    setActionSuccess(null);
    try {
      const updated = await reverseMutation.mutateAsync({
        id: payment.id,
        req: {
          reason: trimmedReason,
          reversalDate: reversalDate.trim() || undefined
        }
      });
      setReverseOpen(false);
      setReverseReason('');
      setReversalDate('');
      setActionSuccess(`Payment ${updated.paymentNumber} reversed.`);
    } catch (err) {
      setActionError(getErrorMessage(err));
    }
  };

  const handleAllocateSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!payment) return;
    setActionError(null);
    setActionSuccess(null);

    if (pendingAllocations.length === 0) {
      setActionError('Enter at least one positive allocation amount.');
      return;
    }

    for (const bill of payableBills) {
      const raw = allocationInputs[bill.id];
      if (!raw) continue;
      const val = Number(raw);
      if (!Number.isFinite(val) || val < 0) {
        setActionError(`Allocation for bill ${bill.billNumber} must be non-negative.`);
        return;
      }
      if (val > bill.outstandingAmount) {
        setActionError(
          `Allocation for bill ${bill.billNumber} (${val}) exceeds outstanding amount (${bill.outstandingAmount}).`
        );
        return;
      }
    }

    if (totalPendingAllocated > payment.unallocatedAmount) {
      setActionError(
        `Total allocation (${totalPendingAllocated}) exceeds unallocated payment credit (${payment.unallocatedAmount}).`
      );
      return;
    }

    try {
      const updated = await allocateMutation.mutateAsync({
        id: payment.id,
        req: { allocations: pendingAllocations }
      });
      setAllocationInputs({});
      setActionSuccess(`Allocated ${formatCurrency(totalPendingAllocated, updated.currencyCode)} to bills.`);
    } catch (err) {
      setActionError(getErrorMessage(err));
    }
  };

  if (paymentQuery.isLoading) {
    return <LoadingState label="Loading supplier payment..." />;
  }

  if (paymentQuery.isError) {
    return (
      <ErrorState
        message={getErrorMessage(paymentQuery.error)}
        onRetry={() => paymentQuery.refetch()}
      />
    );
  }

  if (!payment) {
    return (
      <EmptyState
        title="Supplier payment not found"
        description="The requested supplier payment could not be found."
        action={
          <Link to="/purchasing/payments" className="btn">
            Back to Supplier Payments
          </Link>
        }
      />
    );
  }

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader
        title={`Supplier Payment ${payment.paymentNumber}`}
        subtitle={`Supplier: ${payment.supplierNameSnapshot}`}
        actions={
          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
            <Link to="/purchasing/payments" className="btn">
              Back to Payments
            </Link>

            {status === 'Draft' && (
              <PermissionGate permission="purchasing.payments.post">
                <button
                  type="button"
                  className="btn btn-primary"
                  disabled={isMutating}
                  onClick={handlePost}
                >
                  {postMutation.isPending ? 'Posting...' : 'Post Payment'}
                </button>
              </PermissionGate>
            )}

            {status === 'Draft' && (
              <PermissionGate permission="purchasing.payments.manage">
                <button
                  type="button"
                  className="btn"
                  disabled={isMutating}
                  onClick={handleCancel}
                >
                  {cancelMutation.isPending ? 'Cancelling...' : 'Cancel Payment'}
                </button>
              </PermissionGate>
            )}

            {status === 'Posted' && (
              <PermissionGate permission="purchasing.payments.post">
                <button
                  type="button"
                  className="btn"
                  disabled={isMutating}
                  onClick={() => {
                    setReverseOpen((prev) => !prev);
                    setActionError(null);
                  }}
                >
                  {reverseOpen ? 'Close Reverse Form' : 'Reverse Payment'}
                </button>
              </PermissionGate>
            )}
          </div>
        }
      />

      {actionSuccess && (
        <ConfirmBanner title={actionSuccess} onDismiss={() => setActionSuccess(null)} />
      )}

      {actionError && <ErrorState message={actionError} />}

      <div className="card" style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
        <div
          style={{
            display: 'flex',
            justifyContent: 'space-between',
            alignItems: 'center',
            flexWrap: 'wrap',
            gap: 12
          }}
        >
          <div style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
            <span style={{ fontSize: 18, fontWeight: 700, fontFamily: 'var(--font-mono)' }}>
              {payment.paymentNumber}
            </span>
            <DocumentStatusBadge status={status} />
          </div>
          <div style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>
            Created {formatDateTime(payment.createdAtUtc)}
          </div>
        </div>

        <div
          style={{
            display: 'grid',
            gridTemplateColumns: 'repeat(auto-fit, minmax(180px, 1fr))',
            gap: 12
          }}
        >
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Supplier</div>
            <div style={{ fontWeight: 600 }}>{payment.supplierNameSnapshot}</div>
          </div>
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Payment Date</div>
            <div>{payment.paymentDate}</div>
          </div>
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Method</div>
            <div>{payment.paymentMethod}</div>
          </div>
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Cash / Bank Account</div>
            <div style={{ fontFamily: 'var(--font-mono)' }}>{payment.cashOrBankAccountCode}</div>
          </div>
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Payable Account</div>
            <div style={{ fontFamily: 'var(--font-mono)' }}>
              {payment.payableAccountCode || 'Default AP'}
            </div>
          </div>
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Reference #</div>
            <div>{payment.referenceNumber || '-'}</div>
          </div>
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Amount</div>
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
                <Link
                  to={`/accounting/journals/${payment.postedJournalId}`}
                  style={{ fontFamily: 'var(--font-mono)', fontWeight: 600 }}
                >
                  {payment.postedJournalNumber || payment.postedJournalId}
                </Link>
              ) : (
                '-'
              )}
            </div>
          </div>
          {payment.postedAtUtc && (
            <div>
              <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Posted At</div>
              <div>{formatDateTime(payment.postedAtUtc)}</div>
            </div>
          )}
          {payment.reversedJournalId && (
            <div>
              <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Reversal Journal</div>
              <div>
                <Link
                  to={`/accounting/journals/${payment.reversedJournalId}`}
                  style={{ fontFamily: 'var(--font-mono)', fontWeight: 600 }}
                >
                  View Reversal Journal
                </Link>
              </div>
            </div>
          )}
        </div>

        {payment.notes && (
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Notes</div>
            <div>{payment.notes}</div>
          </div>
        )}

        {payment.reversalReason && (
          <div
            style={{
              padding: '10px 12px',
              borderRadius: 'var(--radius-sm)',
              background: 'var(--color-warning-soft)',
              color: 'var(--color-warning)'
            }}
          >
            <strong>Reversal Reason:</strong> {payment.reversalReason}
            {payment.reversedAtUtc ? ` (${formatDateTime(payment.reversedAtUtc)})` : ''}
          </div>
        )}
      </div>

      {reverseOpen && status === 'Posted' && canPost && (
        <form
          onSubmit={handleReverseSubmit}
          className="card"
          style={{ display: 'flex', flexDirection: 'column', gap: 12 }}
        >
          <h2 style={{ margin: 0, fontSize: 16 }}>Reverse Posted Payment</h2>
          <div
            style={{
              display: 'grid',
              gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))',
              gap: 12
            }}
          >
            <div>
              <label htmlFor="reverse-reason" style={labelStyle}>
                Reversal Reason *
              </label>
              <input
                id="reverse-reason"
                type="text"
                value={reverseReason}
                onChange={(e) => setReverseReason(e.target.value)}
                placeholder="Reason for reversing this payment"
                style={inputStyle}
                required
              />
            </div>
            <div>
              <label htmlFor="reverse-date" style={labelStyle}>
                Reversal Date (Optional)
              </label>
              <input
                id="reverse-date"
                type="date"
                value={reversalDate}
                onChange={(e) => setReversalDate(e.target.value)}
                style={inputStyle}
              />
            </div>
          </div>
          <div style={{ display: 'flex', gap: 8, justifyContent: 'flex-end' }}>
            <button
              type="button"
              className="btn"
              onClick={() => setReverseOpen(false)}
              disabled={reverseMutation.isPending}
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

      <div className="card" style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
        <h2 style={{ margin: 0, fontSize: 16 }}>Bill Allocations</h2>
        {payment.allocations.length === 0 ? (
          <EmptyState
            title="No bill allocations yet"
            description="This payment has not been allocated to any purchase bills."
          />
        ) : (
          <div style={{ overflowX: 'auto' }}>
            <table className="table">
              <thead>
                <tr>
                  <th>Bill #</th>
                  <th>Allocated Amount</th>
                </tr>
              </thead>
              <tbody>
                {payment.allocations.map((alloc) => (
                  <tr key={alloc.id}>
                    <td style={{ fontFamily: 'var(--font-mono)', fontWeight: 600 }}>
                      <Link to={`/purchasing/bills/${alloc.purchaseBillId}`}>
                        {alloc.billNumberSnapshot}
                      </Link>
                    </td>
                    <td>{formatCurrency(alloc.allocatedAmount, payment.currencyCode)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {canShowAllocateForm && (
        <form
          onSubmit={handleAllocateSubmit}
          className="card"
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
            <h2 style={{ margin: 0, fontSize: 16 }}>
              Allocate Unapplied Credit ({formatCurrency(payment.unallocatedAmount, payment.currencyCode)} available)
            </h2>
            <span style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>
              Pending Allocation: <strong>{formatCurrency(totalPendingAllocated, payment.currencyCode)}</strong>
            </span>
          </div>

          {payableBillsQuery.isLoading ? (
            <LoadingState label="Loading open bills for supplier..." />
          ) : payableBillsQuery.isError ? (
            <ErrorState
              message={getErrorMessage(payableBillsQuery.error)}
              onRetry={() => payableBillsQuery.refetch()}
            />
          ) : payableBills.length === 0 ? (
            <EmptyState
              title="No open posted bills"
              description="This supplier currently has no posted bills with an outstanding balance."
            />
          ) : (
            <>
              <div style={{ overflowX: 'auto' }}>
                <table className="table">
                  <thead>
                    <tr>
                      <th>Bill #</th>
                      <th>Bill Date</th>
                      <th>Due Date</th>
                      <th>Outstanding</th>
                      <th>Allocate Amount</th>
                    </tr>
                  </thead>
                  <tbody>
                    {payableBills.map((bill) => (
                      <tr key={bill.id}>
                        <td style={{ fontFamily: 'var(--font-mono)' }}>
                          <Link to={`/purchasing/bills/${bill.id}`}>{bill.billNumber}</Link>
                        </td>
                        <td>{bill.billDate}</td>
                        <td>{bill.dueDate}</td>
                        <td style={{ fontWeight: 600 }}>
                          {formatCurrency(bill.outstandingAmount, bill.currencyCode)}
                        </td>
                        <td style={{ width: 160 }}>
                          <input
                            type="number"
                            step="0.01"
                            min="0"
                            max={Math.min(bill.outstandingAmount, payment.unallocatedAmount)}
                            aria-label={`Allocate to ${bill.billNumber}`}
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
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <div style={{ display: 'flex', justifyContent: 'flex-end' }}>
                <button
                  type="submit"
                  className="btn btn-primary"
                  disabled={allocateMutation.isPending || totalPendingAllocated <= 0}
                >
                  {allocateMutation.isPending ? 'Allocating...' : 'Apply Allocations'}
                </button>
              </div>
            </>
          )}
        </form>
      )}
    </div>
  );
}
