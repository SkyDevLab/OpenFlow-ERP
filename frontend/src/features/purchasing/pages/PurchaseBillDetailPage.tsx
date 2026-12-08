import React, { useMemo, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { normalizePurchaseBillStatus } from '../../../api/purchaseBillsApi';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { usePermission } from '../../../auth/usePermission';
import { ConfirmBanner } from '../../../components/ConfirmBanner';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import { DocumentSummaryHeader } from '../../../components/documents/DocumentSummaryHeader';
import { DocumentTotalsCard } from '../../../components/documents/DocumentTotalsCard';
import {
  DocumentTransitionAction,
  DocumentTransitionBar
} from '../../../components/documents/DocumentTransitionBar';
import { formatCurrency, formatQuantity } from '../../inventory/inventoryFormatters';
import {
  useCancelPurchaseBillMutation,
  usePostPurchaseBillMutation,
  usePurchaseBillDetailQuery,
  usePurchasingPostableAccountsQuery,
  useSubmitPurchaseBillMutation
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

function getErrorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    return error.detail || error.title || error.message;
  }
  if (error instanceof Error) {
    return error.message;
  }
  return 'An unexpected error occurred.';
}

export function PurchaseBillDetailPage() {
  const { id } = useParams<{ id: string }>();
  const { hasPermission } = usePermission();

  const canManage = hasPermission('purchasing.bills.manage');
  const canSubmit = hasPermission('purchasing.bills.submit') || canManage;
  const canPost = hasPermission('purchasing.bills.post') || canManage;

  const billQuery = usePurchaseBillDetailQuery(id);
  const submitMutation = useSubmitPurchaseBillMutation();
  const postMutation = usePostPurchaseBillMutation();
  const cancelMutation = useCancelPurchaseBillMutation();

  const [postOpen, setPostOpen] = useState(false);
  const [payableOverride, setPayableOverride] = useState('');
  const [taxOverride, setTaxOverride] = useState('');
  const [actionError, setActionError] = useState<string | null>(null);
  const [actionSuccess, setActionSuccess] = useState<string | null>(null);

  const postIdempotencyKeyRef = useRef<string | null>(null);
  const accountsQuery = usePurchasingPostableAccountsQuery(postOpen);

  const postableAccounts = accountsQuery.data ?? [];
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

  if (billQuery.isLoading) {
    return <LoadingState label="Loading purchase bill..." />;
  }

  if (billQuery.isError || !billQuery.data) {
    return (
      <ErrorState
        message={billQuery.error ? getErrorMessage(billQuery.error) : 'Purchase bill not found.'}
        onRetry={() => billQuery.refetch()}
      />
    );
  }

  const bill = billQuery.data;
  const statusKey = normalizePurchaseBillStatus(bill.status);
  const isDraft = statusKey === 'draft';
  const isSubmitted = statusKey === 'submitted';
  const canCancel = isDraft || isSubmitted;

  const handleSubmit = async () => {
    setActionError(null);
    setActionSuccess(null);
    try {
      const updated = await submitMutation.mutateAsync(bill.id);
      setActionSuccess(`Bill ${updated.billNumber} submitted.`);
    } catch (error) {
      setActionError(getErrorMessage(error));
    }
  };

  const handlePost = async (e: React.FormEvent) => {
    e.preventDefault();
    setActionError(null);
    setActionSuccess(null);

    if (!postIdempotencyKeyRef.current) {
      postIdempotencyKeyRef.current =
        typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
          ? crypto.randomUUID()
          : `bill-post-${Date.now()}-${Math.random().toString(36).slice(2, 10)}`;
    }

    try {
      const updated = await postMutation.mutateAsync({
        id: bill.id,
        req: {
          payableAccountCode: payableOverride.trim() || bill.payableAccountCode || null,
          taxAccountCode: taxOverride.trim() || bill.taxAccountCode || null
        },
        idempotencyKey: postIdempotencyKeyRef.current
      });
      postIdempotencyKeyRef.current = null;
      setPostOpen(false);
      setActionSuccess(`Bill ${updated.billNumber} posted to General Ledger.`);
    } catch (error) {
      setActionError(getErrorMessage(error));
    }
  };

  const handleCancel = async () => {
    setActionError(null);
    setActionSuccess(null);
    try {
      const updated = await cancelMutation.mutateAsync(bill.id);
      setActionSuccess(`Bill ${updated.billNumber} cancelled.`);
    } catch (error) {
      setActionError(getErrorMessage(error));
    }
  };

  const transitionActions: DocumentTransitionAction[] = [];

  if (isDraft && canSubmit) {
    transitionActions.push({
      label: submitMutation.isPending ? 'Submitting...' : 'Submit Bill',
      variant: 'primary',
      disabled: submitMutation.isPending,
      confirmMessage: `Submit purchase bill ${bill.billNumber}?`,
      onClick: () => {
        void handleSubmit();
      }
    });
  }

  if (isSubmitted && canPost) {
    transitionActions.push({
      label: postOpen ? 'Close Post Panel' : 'Post to GL',
      variant: 'primary',
      disabled: postMutation.isPending,
      onClick: () => {
        setActionError(null);
        setPayableOverride(bill.payableAccountCode ?? '');
        setTaxOverride(bill.taxAccountCode ?? '');
        setPostOpen((v) => !v);
      }
    });
  }

  if (canCancel && canManage) {
    transitionActions.push({
      label: cancelMutation.isPending ? 'Cancelling...' : 'Cancel Bill',
      disabled: cancelMutation.isPending,
      confirmMessage: `Cancel purchase bill ${bill.billNumber}?`,
      onClick: () => {
        void handleCancel();
      }
    });
  }

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader
        title={`Bill ${bill.billNumber}`}
        subtitle={`Supplier: ${bill.supplierName}`}
        actions={<DocumentTransitionBar actions={transitionActions} />}
      />

      {actionError && (
        <div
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
          {bill.postedJournalId && (
            <Link to={`/accounting/journals/${bill.postedJournalId}`}>
              View Posted Journal Entry →
            </Link>
          )}
        </ConfirmBanner>
      )}

      <DocumentSummaryHeader
        documentNumber={bill.billNumber}
        status={String(bill.status)}
        partyLabel="Supplier"
        partyName={bill.supplierName}
        documentDate={bill.billDate}
        expectedDateLabel="Due Date"
        expectedDate={bill.dueDate}
        currencyCode={bill.currencyCode}
        referenceNumber={bill.supplierInvoiceNumber}
        backTo="/purchasing/bills"
        backLabel="Back to Bills"
      />

      <div
        className="card"
        style={{
          display: 'grid',
          gridTemplateColumns: 'repeat(auto-fit, minmax(180px, 1fr))',
          gap: 12
        }}
      >
        <div>
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Purchase Order</div>
          <div style={{ fontWeight: 600 }}>
            <Link to={`/purchasing/orders/${bill.purchaseOrderId}`}>
              {bill.purchaseOrderNumber}
            </Link>
          </div>
        </div>
        <div>
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Supplier Invoice #</div>
          <div style={{ fontWeight: 500, fontFamily: 'var(--font-mono)' }}>
            {bill.supplierInvoiceNumber}
          </div>
        </div>
        <div>
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Payable Account</div>
          <div style={{ fontWeight: 500 }}>{bill.payableAccountCode || 'Default AP'}</div>
        </div>
        <div>
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Tax Account</div>
          <div style={{ fontWeight: 500 }}>{bill.taxAccountCode || 'Default Tax'}</div>
        </div>
        {bill.postedJournalId && (
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Posted Journal</div>
            <div style={{ fontWeight: 600 }}>
              <Link to={`/accounting/journals/${bill.postedJournalId}`}>
                Open Journal Entry →
              </Link>
            </div>
          </div>
        )}
        {bill.notes && (
          <div style={{ gridColumn: '1 / -1' }}>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Notes</div>
            <div>{bill.notes}</div>
          </div>
        )}
      </div>

      {postOpen && isSubmitted && (
        <PermissionGate anyOf={['purchasing.bills.post', 'purchasing.bills.manage']}>
          <form
            onSubmit={handlePost}
            className="card"
            style={{ display: 'flex', flexDirection: 'column', gap: 12 }}
          >
            <h2 style={{ margin: 0, fontSize: 16 }}>Post Purchase Bill to General Ledger</h2>
            <div
              style={{
                display: 'grid',
                gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))',
                gap: 12
              }}
            >
              <div>
                <label style={labelStyle} htmlFor="post-ap-account">
                  Payable Account Override (optional)
                </label>
                <select
                  id="post-ap-account"
                  style={inputStyle}
                  value={payableOverride}
                  onChange={(e) => setPayableOverride(e.target.value)}
                >
                  <option value="">Use bill / default AP account</option>
                  {payableAccounts.map((acc) => (
                    <option key={acc.id} value={acc.code}>
                      {acc.code} — {acc.name}
                    </option>
                  ))}
                </select>
              </div>
              <div>
                <label style={labelStyle} htmlFor="post-bill-tax-account">
                  Tax Account Override (optional)
                </label>
                <select
                  id="post-bill-tax-account"
                  style={inputStyle}
                  value={taxOverride}
                  onChange={(e) => setTaxOverride(e.target.value)}
                >
                  <option value="">Use bill / default Tax account</option>
                  {taxAccounts.map((acc) => (
                    <option key={acc.id} value={acc.code}>
                      {acc.code} — {acc.name}
                    </option>
                  ))}
                </select>
              </div>
            </div>
            <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
              <button
                type="button"
                className="btn"
                onClick={() => setPostOpen(false)}
                disabled={postMutation.isPending}
              >
                Cancel
              </button>
              <button type="submit" className="btn btn-primary" disabled={postMutation.isPending}>
                {postMutation.isPending ? 'Posting...' : 'Confirm & Post'}
              </button>
            </div>
          </form>
        </PermissionGate>
      )}

      <div className="card" style={{ padding: 0, overflowX: 'auto' }}>
        <table className="data-table">
          <thead>
            <tr>
              <th>#</th>
              <th>SKU</th>
              <th>Product</th>
              <th style={{ textAlign: 'right' }}>Qty</th>
              <th style={{ textAlign: 'right' }}>Unit Price</th>
              <th style={{ textAlign: 'right' }}>Discount</th>
              <th style={{ textAlign: 'right' }}>Tax %</th>
              <th style={{ textAlign: 'right' }}>Tax Amount</th>
              <th>Expense Account</th>
              <th style={{ textAlign: 'right' }}>Line Total</th>
            </tr>
          </thead>
          <tbody>
            {bill.lines.map((line) => (
              <tr key={line.id}>
                <td>{line.lineNumber}</td>
                <td style={{ fontFamily: 'var(--font-mono)' }}>{line.productSku}</td>
                <td>
                  <div>{line.productName}</div>
                  <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                    {line.unitAbbreviation}
                  </div>
                </td>
                <td style={{ textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                  {formatQuantity(line.quantity)}
                </td>
                <td style={{ textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                  {formatCurrency(line.unitPrice, bill.currencyCode)}
                </td>
                <td style={{ textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                  {formatCurrency(line.discountAmount, bill.currencyCode)}
                </td>
                <td style={{ textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                  {line.taxRatePercent}%
                </td>
                <td style={{ textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                  {formatCurrency(line.taxAmount, bill.currencyCode)}
                </td>
                <td style={{ fontFamily: 'var(--font-mono)' }}>
                  {line.expenseAccountCode}
                  {line.expenseAccountName ? ` (${line.expenseAccountName})` : ''}
                </td>
                <td style={{ textAlign: 'right', fontVariantNumeric: 'tabular-nums', fontWeight: 600 }}>
                  {formatCurrency(line.lineTotal, bill.currencyCode)}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 16, flexWrap: 'wrap' }}>
        <div
          className="card"
          style={{
            display: 'flex',
            flexDirection: 'column',
            justifyContent: 'space-between',
            gap: 10,
            minWidth: 240
          }}
        >
          <div style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>Payment Status</div>
          <div style={{ display: 'flex', justifyContent: 'space-between', gap: 16 }}>
            <span style={{ color: 'var(--color-text-muted)' }}>Paid</span>
            <span style={{ fontVariantNumeric: 'tabular-nums' }}>
              {formatCurrency(bill.paidAmount ?? 0, bill.currencyCode)}
            </span>
          </div>
          <div
            style={{
              display: 'flex',
              justifyContent: 'space-between',
              gap: 16,
              paddingTop: 10,
              borderTop: '1px solid var(--color-border)',
              fontWeight: 700,
              fontSize: 16
            }}
          >
            <span>Outstanding</span>
            <span style={{ fontVariantNumeric: 'tabular-nums' }}>
              {formatCurrency(bill.outstandingAmount, bill.currencyCode)}
            </span>
          </div>
        </div>

        <DocumentTotalsCard
          subtotal={bill.subtotal}
          taxTotal={bill.taxTotal}
          grandTotal={bill.grandTotal}
          currencyCode={bill.currencyCode}
        />
      </div>
    </div>
  );
}
