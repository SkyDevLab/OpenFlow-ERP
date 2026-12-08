import React, { useMemo, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { normalizeSalesInvoiceStatus } from '../../../api/salesInvoicesApi';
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
  useCancelSalesInvoiceMutation,
  usePostSalesInvoiceMutation,
  useSalesInvoiceDetailQuery,
  useSalesPostableAccountsQuery,
  useSubmitSalesInvoiceMutation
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

function getErrorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    return error.detail || error.title || error.message;
  }
  if (error instanceof Error) {
    return error.message;
  }
  return 'An unexpected error occurred.';
}

export function SalesInvoiceDetailPage() {
  const { id } = useParams<{ id: string }>();
  const { hasPermission } = usePermission();

  const canManage = hasPermission('sales.invoices.manage');
  const canSubmit = hasPermission('sales.invoices.submit') || canManage;
  const canPost = hasPermission('sales.invoices.post') || canManage;

  const invoiceQuery = useSalesInvoiceDetailQuery(id);
  const submitMutation = useSubmitSalesInvoiceMutation();
  const postMutation = usePostSalesInvoiceMutation();
  const cancelMutation = useCancelSalesInvoiceMutation();

  const [postOpen, setPostOpen] = useState(false);
  const [receivableOverride, setReceivableOverride] = useState('');
  const [taxOverride, setTaxOverride] = useState('');
  const [actionError, setActionError] = useState<string | null>(null);
  const [actionSuccess, setActionSuccess] = useState<string | null>(null);

  const postIdempotencyKeyRef = useRef<string | null>(null);
  const accountsQuery = useSalesPostableAccountsQuery(postOpen);

  const postableAccounts = accountsQuery.data ?? [];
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

  if (invoiceQuery.isLoading) {
    return <LoadingState label="Loading sales invoice..." />;
  }

  if (invoiceQuery.isError || !invoiceQuery.data) {
    return (
      <ErrorState
        message={
          invoiceQuery.error ? getErrorMessage(invoiceQuery.error) : 'Sales invoice not found.'
        }
        onRetry={() => invoiceQuery.refetch()}
      />
    );
  }

  const invoice = invoiceQuery.data;
  const statusKey = normalizeSalesInvoiceStatus(invoice.status);
  const isDraft = statusKey === 'draft';
  const isSubmitted = statusKey === 'submitted';
  const canCancel = isDraft || isSubmitted;

  const handleSubmit = async () => {
    setActionError(null);
    setActionSuccess(null);
    try {
      const updated = await submitMutation.mutateAsync(invoice.id);
      setActionSuccess(`Invoice ${updated.invoiceNumber} submitted.`);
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
          : `inv-post-${Date.now()}-${Math.random().toString(36).slice(2, 10)}`;
    }

    try {
      const updated = await postMutation.mutateAsync({
        id: invoice.id,
        req: {
          receivableAccountCode: receivableOverride.trim() || invoice.receivableAccountCode || null,
          taxAccountCode: taxOverride.trim() || invoice.taxAccountCode || null
        },
        idempotencyKey: postIdempotencyKeyRef.current
      });
      postIdempotencyKeyRef.current = null;
      setPostOpen(false);
      setActionSuccess(`Invoice ${updated.invoiceNumber} posted to General Ledger.`);
    } catch (error) {
      setActionError(getErrorMessage(error));
    }
  };

  const handleCancel = async () => {
    setActionError(null);
    setActionSuccess(null);
    try {
      const updated = await cancelMutation.mutateAsync(invoice.id);
      setActionSuccess(`Invoice ${updated.invoiceNumber} cancelled.`);
    } catch (error) {
      setActionError(getErrorMessage(error));
    }
  };

  const transitionActions: DocumentTransitionAction[] = [];

  if (isDraft && canSubmit) {
    transitionActions.push({
      label: submitMutation.isPending ? 'Submitting...' : 'Submit Invoice',
      variant: 'primary',
      disabled: submitMutation.isPending,
      confirmMessage: `Submit sales invoice ${invoice.invoiceNumber}?`,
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
        setReceivableOverride(invoice.receivableAccountCode ?? '');
        setTaxOverride(invoice.taxAccountCode ?? '');
        setPostOpen((v) => !v);
      }
    });
  }

  if (canCancel && canManage) {
    transitionActions.push({
      label: cancelMutation.isPending ? 'Cancelling...' : 'Cancel Invoice',
      disabled: cancelMutation.isPending,
      confirmMessage: `Cancel sales invoice ${invoice.invoiceNumber}?`,
      onClick: () => {
        void handleCancel();
      }
    });
  }

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader
        title={`Invoice ${invoice.invoiceNumber}`}
        subtitle={`Customer: ${invoice.customerName}`}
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
          {invoice.postedJournalId && (
            <Link to={`/accounting/journals/${invoice.postedJournalId}`}>
              View Posted Journal Entry →
            </Link>
          )}
        </ConfirmBanner>
      )}

      <DocumentSummaryHeader
        documentNumber={invoice.invoiceNumber}
        status={String(invoice.status)}
        partyLabel="Customer"
        partyName={invoice.customerName}
        documentDate={invoice.invoiceDate}
        expectedDateLabel="Due Date"
        expectedDate={invoice.dueDate}
        currencyCode={invoice.currencyCode}
        referenceNumber={invoice.referenceNumber}
        backTo="/sales/invoices"
        backLabel="Back to Invoices"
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
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Sales Order</div>
          <div style={{ fontWeight: 600 }}>
            <Link to={`/sales/orders/${invoice.salesOrderId}`}>{invoice.salesOrderNumber}</Link>
          </div>
        </div>
        <div>
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Receivable Account</div>
          <div style={{ fontWeight: 500 }}>{invoice.receivableAccountCode || 'Default AR'}</div>
        </div>
        <div>
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Tax Account</div>
          <div style={{ fontWeight: 500 }}>{invoice.taxAccountCode || 'Default Tax'}</div>
        </div>
        {invoice.postedJournalId && (
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Posted Journal</div>
            <div style={{ fontWeight: 600 }}>
              <Link to={`/accounting/journals/${invoice.postedJournalId}`}>
                Open Journal Entry →
              </Link>
            </div>
          </div>
        )}
        {invoice.notes && (
          <div style={{ gridColumn: '1 / -1' }}>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Notes</div>
            <div>{invoice.notes}</div>
          </div>
        )}
      </div>

      {postOpen && isSubmitted && (
        <PermissionGate anyOf={['sales.invoices.post', 'sales.invoices.manage']}>
          <form
            onSubmit={handlePost}
            className="card"
            style={{ display: 'flex', flexDirection: 'column', gap: 12 }}
          >
            <h2 style={{ margin: 0, fontSize: 16 }}>Post Sales Invoice to General Ledger</h2>
            <div
              style={{
                display: 'grid',
                gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))',
                gap: 12
              }}
            >
              <div>
                <label style={labelStyle} htmlFor="post-ar-account">
                  Receivable Account Override (optional)
                </label>
                <select
                  id="post-ar-account"
                  style={inputStyle}
                  value={receivableOverride}
                  onChange={(e) => setReceivableOverride(e.target.value)}
                >
                  <option value="">Use invoice / default AR account</option>
                  {receivableAccounts.map((acc) => (
                    <option key={acc.id} value={acc.code}>
                      {acc.code} — {acc.name}
                    </option>
                  ))}
                </select>
              </div>
              <div>
                <label style={labelStyle} htmlFor="post-tax-account">
                  Tax Account Override (optional)
                </label>
                <select
                  id="post-tax-account"
                  style={inputStyle}
                  value={taxOverride}
                  onChange={(e) => setTaxOverride(e.target.value)}
                >
                  <option value="">Use invoice / default Tax account</option>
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
              <th>Revenue Account</th>
              <th style={{ textAlign: 'right' }}>Line Total</th>
            </tr>
          </thead>
          <tbody>
            {invoice.lines.map((line) => (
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
                  {formatCurrency(line.unitPrice, invoice.currencyCode)}
                </td>
                <td style={{ textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                  {formatCurrency(line.discountAmount, invoice.currencyCode)}
                </td>
                <td style={{ textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                  {line.taxRatePercent}%
                </td>
                <td style={{ textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                  {formatCurrency(line.taxAmount, invoice.currencyCode)}
                </td>
                <td style={{ fontFamily: 'var(--font-mono)' }}>
                  {line.revenueAccountCode}
                  {line.revenueAccountName ? ` (${line.revenueAccountName})` : ''}
                </td>
                <td style={{ textAlign: 'right', fontVariantNumeric: 'tabular-nums', fontWeight: 600 }}>
                  {formatCurrency(line.lineTotal, invoice.currencyCode)}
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
              {formatCurrency(invoice.paidAmount ?? 0, invoice.currencyCode)}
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
              {formatCurrency(invoice.outstandingAmount, invoice.currencyCode)}
            </span>
          </div>
        </div>

        <DocumentTotalsCard
          subtotal={invoice.subtotal}
          taxTotal={invoice.taxTotal}
          grandTotal={invoice.grandTotal}
          currencyCode={invoice.currencyCode}
        />
      </div>
    </div>
  );
}
