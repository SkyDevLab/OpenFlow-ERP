import React, { useEffect, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import { DocumentStatusBadge } from '../../../components/documents/DocumentStatusBadge';
import { formatCurrency } from '../../inventory/inventoryFormatters';
import {
  useCustomerDetailQuery,
  useQuotationsQuery,
  useSalesOrdersQuery,
  useToggleCustomerStatusMutation,
  useUpdateCustomerMutation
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

export function CustomerDetailPage() {
  const { id } = useParams<{ id: string }>();
  const customerQuery = useCustomerDetailQuery(id);
  const quotationsQuery = useQuotationsQuery({ customerId: id, page: 1, pageSize: 10 });
  const ordersQuery = useSalesOrdersQuery({ customerId: id, page: 1, pageSize: 10 });

  const updateMutation = useUpdateCustomerMutation(id ?? '');
  const toggleStatusMutation = useToggleCustomerStatusMutation();

  const [editing, setEditing] = useState(false);
  const [code, setCode] = useState('');
  const [name, setName] = useState('');
  const [email, setEmail] = useState('');
  const [phone, setPhone] = useState('');
  const [taxId, setTaxId] = useState('');
  const [paymentTermsDays, setPaymentTermsDays] = useState('30');
  const [billingAddress, setBillingAddress] = useState('');
  const [shippingAddress, setShippingAddress] = useState('');
  const [notes, setNotes] = useState('');
  const [formError, setFormError] = useState<string | null>(null);

  useEffect(() => {
    const c = customerQuery.data;
    if (!c) return;
    setCode(c.code);
    setName(c.name);
    setEmail(c.email ?? '');
    setPhone(c.phone ?? '');
    setTaxId(c.taxId ?? '');
    setPaymentTermsDays(String(c.paymentTermsDays));
    setBillingAddress(c.billingAddress ?? '');
    setShippingAddress(c.shippingAddress ?? '');
    setNotes(c.notes ?? '');
  }, [customerQuery.data]);

  if (customerQuery.isLoading) {
    return <LoadingState label="Loading customer details..." />;
  }

  if (customerQuery.isError || !customerQuery.data) {
    return (
      <ErrorState
        message={customerQuery.error ? getErrorMessage(customerQuery.error) : 'Customer not found.'}
        onRetry={() => customerQuery.refetch()}
      />
    );
  }

  const customer = customerQuery.data;

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    setFormError(null);
    const parsedTerms = Number.parseInt(paymentTermsDays, 10);
    if (!code.trim() || !name.trim()) {
      setFormError('Code and name are required.');
      return;
    }
    if (Number.isNaN(parsedTerms) || parsedTerms < 0) {
      setFormError('Payment terms days must be zero or greater.');
      return;
    }

    try {
      await updateMutation.mutateAsync({
        code: code.trim(),
        name: name.trim(),
        email: email.trim() || null,
        phone: phone.trim() || null,
        taxId: taxId.trim() || null,
        billingAddress: billingAddress.trim() || null,
        shippingAddress: shippingAddress.trim() || null,
        paymentTermsDays: parsedTerms,
        notes: notes.trim() || null
      });
      setEditing(false);
    } catch (err) {
      setFormError(getErrorMessage(err));
    }
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader
        title={`${customer.code} · ${customer.name}`}
        subtitle={customer.isActive ? 'Active Customer' : 'Inactive Customer'}
        actions={
          <>
            <Link to="/sales/customers" className="btn">
              ← Back to Customers
            </Link>
            <PermissionGate permission="sales.customers.manage">
              <button
                type="button"
                className="btn"
                disabled={toggleStatusMutation.isPending}
                onClick={() =>
                  toggleStatusMutation.mutate({ id: customer.id, activate: !customer.isActive })
                }
              >
                {customer.isActive ? 'Deactivate' : 'Activate'}
              </button>
              <button
                type="button"
                className="btn btn-primary"
                onClick={() => {
                  setEditing((prev) => !prev);
                  setFormError(null);
                }}
              >
                {editing ? 'Cancel Edit' : 'Edit Customer'}
              </button>
            </PermissionGate>
          </>
        }
      />

      {editing ? (
        <form className="card" onSubmit={handleSave} style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
          <div style={{ fontWeight: 600, fontSize: 16 }}>Edit Customer</div>
          {formError && <div className="alert-error">{formError}</div>}

          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', gap: 12 }}>
            <div>
              <label style={labelStyle} htmlFor="edit-code">Code *</label>
              <input id="edit-code" type="text" value={code} onChange={(e) => setCode(e.target.value)} style={inputStyle} />
            </div>
            <div>
              <label style={labelStyle} htmlFor="edit-name">Name *</label>
              <input id="edit-name" type="text" value={name} onChange={(e) => setName(e.target.value)} style={inputStyle} />
            </div>
            <div>
              <label style={labelStyle} htmlFor="edit-email">Email</label>
              <input id="edit-email" type="email" value={email} onChange={(e) => setEmail(e.target.value)} style={inputStyle} />
            </div>
            <div>
              <label style={labelStyle} htmlFor="edit-phone">Phone</label>
              <input id="edit-phone" type="text" value={phone} onChange={(e) => setPhone(e.target.value)} style={inputStyle} />
            </div>
            <div>
              <label style={labelStyle} htmlFor="edit-tax">Tax ID</label>
              <input id="edit-tax" type="text" value={taxId} onChange={(e) => setTaxId(e.target.value)} style={inputStyle} />
            </div>
            <div>
              <label style={labelStyle} htmlFor="edit-terms">Payment Terms (Days)</label>
              <input id="edit-terms" type="number" min="0" value={paymentTermsDays} onChange={(e) => setPaymentTermsDays(e.target.value)} style={inputStyle} />
            </div>
          </div>

          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(260px, 1fr))', gap: 12 }}>
            <div>
              <label style={labelStyle} htmlFor="edit-billing">Billing Address</label>
              <textarea id="edit-billing" rows={2} value={billingAddress} onChange={(e) => setBillingAddress(e.target.value)} style={inputStyle} />
            </div>
            <div>
              <label style={labelStyle} htmlFor="edit-shipping">Shipping Address</label>
              <textarea id="edit-shipping" rows={2} value={shippingAddress} onChange={(e) => setShippingAddress(e.target.value)} style={inputStyle} />
            </div>
          </div>

          <div>
            <label style={labelStyle} htmlFor="edit-notes">Notes</label>
            <textarea id="edit-notes" rows={2} value={notes} onChange={(e) => setNotes(e.target.value)} style={inputStyle} />
          </div>

          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
            <button type="button" className="btn" onClick={() => setEditing(false)}>Cancel</button>
            <button type="submit" className="btn btn-primary" disabled={updateMutation.isPending}>
              {updateMutation.isPending ? 'Saving...' : 'Save Changes'}
            </button>
          </div>
        </form>
      ) : (
        <div className="card" style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', gap: 14 }}>
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Email</div>
            <div>{customer.email || '-'}</div>
          </div>
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Phone</div>
            <div>{customer.phone || '-'}</div>
          </div>
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Tax ID</div>
            <div>{customer.taxId || '-'}</div>
          </div>
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Payment Terms</div>
            <div>{customer.paymentTermsDays} days</div>
          </div>
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Billing Address</div>
            <div style={{ whiteSpace: 'pre-wrap' }}>{customer.billingAddress || '-'}</div>
          </div>
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Shipping Address</div>
            <div style={{ whiteSpace: 'pre-wrap' }}>{customer.shippingAddress || '-'}</div>
          </div>
          {customer.notes && (
            <div style={{ gridColumn: '1 / -1' }}>
              <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Notes</div>
              <div style={{ whiteSpace: 'pre-wrap' }}>{customer.notes}</div>
            </div>
          )}
        </div>
      )}

      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(340px, 1fr))', gap: 16 }}>
        <div className="card">
          <div style={{ fontWeight: 600, marginBottom: 10 }}>Recent Quotations</div>
          {quotationsQuery.isLoading ? (
            <LoadingState label="Loading quotations..." />
          ) : (quotationsQuery.data?.items.length ?? 0) === 0 ? (
            <div style={{ color: 'var(--color-text-muted)' }}>No quotations for this customer.</div>
          ) : (
            <table style={{ width: '100%', borderCollapse: 'collapse' }}>
              <thead>
                <tr style={{ borderBottom: '1px solid var(--color-border)', textAlign: 'left' }}>
                  <th style={{ padding: '6px 8px' }}>Number</th>
                  <th style={{ padding: '6px 8px' }}>Date</th>
                  <th style={{ padding: '6px 8px' }}>Status</th>
                  <th style={{ padding: '6px 8px', textAlign: 'right' }}>Total</th>
                </tr>
              </thead>
              <tbody>
                {quotationsQuery.data!.items.map((q) => (
                  <tr key={q.id} style={{ borderBottom: '1px solid var(--color-border)' }}>
                    <td style={{ padding: '6px 8px', fontFamily: 'var(--font-mono)' }}>{q.quotationNumber}</td>
                    <td style={{ padding: '6px 8px' }}>{q.quotationDate}</td>
                    <td style={{ padding: '6px 8px' }}><DocumentStatusBadge status={q.status} /></td>
                    <td style={{ padding: '6px 8px', textAlign: 'right' }}>
                      {formatCurrency(q.grandTotal, q.currencyCode)}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>

        <div className="card">
          <div style={{ fontWeight: 600, marginBottom: 10 }}>Recent Sales Orders</div>
          {ordersQuery.isLoading ? (
            <LoadingState label="Loading sales orders..." />
          ) : (ordersQuery.data?.items.length ?? 0) === 0 ? (
            <div style={{ color: 'var(--color-text-muted)' }}>No sales orders for this customer.</div>
          ) : (
            <table style={{ width: '100%', borderCollapse: 'collapse' }}>
              <thead>
                <tr style={{ borderBottom: '1px solid var(--color-border)', textAlign: 'left' }}>
                  <th style={{ padding: '6px 8px' }}>Number</th>
                  <th style={{ padding: '6px 8px' }}>Date</th>
                  <th style={{ padding: '6px 8px' }}>Status</th>
                  <th style={{ padding: '6px 8px', textAlign: 'right' }}>Total</th>
                </tr>
              </thead>
              <tbody>
                {ordersQuery.data!.items.map((o) => (
                  <tr key={o.id} style={{ borderBottom: '1px solid var(--color-border)' }}>
                    <td style={{ padding: '6px 8px', fontFamily: 'var(--font-mono)' }}>
                      <Link to={`/sales/orders/${o.id}`}>{o.orderNumber}</Link>
                    </td>
                    <td style={{ padding: '6px 8px' }}>{o.orderDate}</td>
                    <td style={{ padding: '6px 8px' }}><DocumentStatusBadge status={o.status} /></td>
                    <td style={{ padding: '6px 8px', textAlign: 'right' }}>
                      {formatCurrency(o.grandTotal, o.currencyCode)}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      </div>
    </div>
  );
}
