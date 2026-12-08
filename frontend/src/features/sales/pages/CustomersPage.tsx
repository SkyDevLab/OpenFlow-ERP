import React, { useState } from 'react';
import { Link } from 'react-router-dom';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { EmptyState } from '../../../components/EmptyState';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import { useCreateCustomerMutation, useCustomersQuery } from '../hooks/useSales';

type ActiveFilter = 'all' | 'active' | 'inactive';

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

export function CustomersPage() {
  const [activeFilter, setActiveFilter] = useState<ActiveFilter>('active');
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const pageSize = 20;

  const [showCreateForm, setShowCreateForm] = useState(false);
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

  const isActiveParam = activeFilter === 'all' ? undefined : activeFilter === 'active';
  const customersQuery = useCustomersQuery({
    search: search.trim() || undefined,
    isActive: isActiveParam,
    page,
    pageSize
  });

  const createMutation = useCreateCustomerMutation();

  const resetForm = () => {
    setCode('');
    setName('');
    setEmail('');
    setPhone('');
    setTaxId('');
    setPaymentTermsDays('30');
    setBillingAddress('');
    setShippingAddress('');
    setNotes('');
    setFormError(null);
  };

  const handleCreateSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setFormError(null);

    const trimmedCode = code.trim();
    const trimmedName = name.trim();
    const parsedTerms = Number.parseInt(paymentTermsDays, 10);

    if (!trimmedCode || !trimmedName) {
      setFormError('Customer code and name are required.');
      return;
    }

    if (Number.isNaN(parsedTerms) || parsedTerms < 0) {
      setFormError('Payment terms days must be zero or greater.');
      return;
    }

    try {
      await createMutation.mutateAsync({
        code: trimmedCode,
        name: trimmedName,
        email: email.trim() || null,
        phone: phone.trim() || null,
        taxId: taxId.trim() || null,
        billingAddress: billingAddress.trim() || null,
        shippingAddress: shippingAddress.trim() || null,
        paymentTermsDays: parsedTerms,
        notes: notes.trim() || null
      });
      resetForm();
      setShowCreateForm(false);
    } catch (err) {
      setFormError(getErrorMessage(err));
    }
  };

  const totalCount = customersQuery.data?.totalCount ?? 0;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader
        title="Customers"
        subtitle="Manage customer accounts, billing details, and payment terms."
        actions={
          <PermissionGate permission="sales.customers.manage">
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => {
                setShowCreateForm((prev) => !prev);
                setFormError(null);
              }}
            >
              {showCreateForm ? 'Close Form' : '+ New Customer'}
            </button>
          </PermissionGate>
        }
      />

      {showCreateForm && (
        <PermissionGate permission="sales.customers.manage">
          <form className="card" onSubmit={handleCreateSubmit} style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
            <div style={{ fontWeight: 600, fontSize: 16 }}>Create Customer</div>
            {formError && <div className="alert-error">{formError}</div>}

            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', gap: 12 }}>
              <div>
                <label style={labelStyle} htmlFor="customer-code">Code *</label>
                <input
                  id="customer-code"
                  type="text"
                  value={code}
                  onChange={(e) => setCode(e.target.value)}
                  placeholder="CUST-001"
                  style={inputStyle}
                />
              </div>
              <div>
                <label style={labelStyle} htmlFor="customer-name">Name *</label>
                <input
                  id="customer-name"
                  type="text"
                  value={name}
                  onChange={(e) => setName(e.target.value)}
                  placeholder="Acme Corporation"
                  style={inputStyle}
                />
              </div>
              <div>
                <label style={labelStyle} htmlFor="customer-email">Email</label>
                <input
                  id="customer-email"
                  type="email"
                  value={email}
                  onChange={(e) => setEmail(e.target.value)}
                  placeholder="orders@acme.com"
                  style={inputStyle}
                />
              </div>
              <div>
                <label style={labelStyle} htmlFor="customer-phone">Phone</label>
                <input
                  id="customer-phone"
                  type="text"
                  value={phone}
                  onChange={(e) => setPhone(e.target.value)}
                  style={inputStyle}
                />
              </div>
              <div>
                <label style={labelStyle} htmlFor="customer-tax">Tax ID</label>
                <input
                  id="customer-tax"
                  type="text"
                  value={taxId}
                  onChange={(e) => setTaxId(e.target.value)}
                  style={inputStyle}
                />
              </div>
              <div>
                <label style={labelStyle} htmlFor="customer-terms">Payment Terms (Days)</label>
                <input
                  id="customer-terms"
                  type="number"
                  min="0"
                  value={paymentTermsDays}
                  onChange={(e) => setPaymentTermsDays(e.target.value)}
                  style={inputStyle}
                />
              </div>
            </div>

            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(260px, 1fr))', gap: 12 }}>
              <div>
                <label style={labelStyle} htmlFor="customer-billing">Billing Address</label>
                <textarea
                  id="customer-billing"
                  rows={2}
                  value={billingAddress}
                  onChange={(e) => setBillingAddress(e.target.value)}
                  style={inputStyle}
                />
              </div>
              <div>
                <label style={labelStyle} htmlFor="customer-shipping">Shipping Address</label>
                <textarea
                  id="customer-shipping"
                  rows={2}
                  value={shippingAddress}
                  onChange={(e) => setShippingAddress(e.target.value)}
                  style={inputStyle}
                />
              </div>
            </div>

            <div>
              <label style={labelStyle} htmlFor="customer-notes">Notes</label>
              <textarea
                id="customer-notes"
                rows={2}
                value={notes}
                onChange={(e) => setNotes(e.target.value)}
                style={inputStyle}
              />
            </div>

            <div style={{ display: 'flex', gap: 8, justifyContent: 'flex-end' }}>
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
                {createMutation.isPending ? 'Saving...' : 'Create Customer'}
              </button>
            </div>
          </form>
        </PermissionGate>
      )}

      <div className="card" style={{ display: 'flex', gap: 12, alignItems: 'center', flexWrap: 'wrap' }}>
        <input
          type="search"
          aria-label="Search customers"
          placeholder="Search by code, name, or email..."
          value={search}
          onChange={(e) => {
            setSearch(e.target.value);
            setPage(1);
          }}
          style={{ ...inputStyle, maxWidth: 320 }}
        />

        <div style={{ display: 'flex', gap: 6 }}>
          {(['active', 'inactive', 'all'] as ActiveFilter[]).map((filter) => (
            <button
              key={filter}
              type="button"
              className={activeFilter === filter ? 'btn btn-primary' : 'btn'}
              onClick={() => {
                setActiveFilter(filter);
                setPage(1);
              }}
            >
              {filter.charAt(0).toUpperCase() + filter.slice(1)}
            </button>
          ))}
        </div>
      </div>

      {customersQuery.isLoading ? (
        <LoadingState label="Loading customers..." />
      ) : customersQuery.isError ? (
        <ErrorState
          message={getErrorMessage(customersQuery.error)}
          onRetry={() => customersQuery.refetch()}
        />
      ) : (customersQuery.data?.items.length ?? 0) === 0 ? (
        <EmptyState
          title="No customers found"
          description="Create a customer to start issuing sales quotations and orders."
        />
      ) : (
        <div className="card" style={{ padding: 0, overflowX: 'auto' }}>
          <table style={{ width: '100%', borderCollapse: 'collapse' }}>
            <thead>
              <tr style={{ borderBottom: '1px solid var(--color-border)', textAlign: 'left' }}>
                <th style={{ padding: '10px 14px' }}>Code</th>
                <th style={{ padding: '10px 14px' }}>Name</th>
                <th style={{ padding: '10px 14px' }}>Email</th>
                <th style={{ padding: '10px 14px' }}>Phone</th>
                <th style={{ padding: '10px 14px' }}>Terms</th>
                <th style={{ padding: '10px 14px' }}>Status</th>
                <th style={{ padding: '10px 14px', textAlign: 'right' }}>Actions</th>
              </tr>
            </thead>
            <tbody>
              {customersQuery.data!.items.map((customer) => (
                <tr key={customer.id} style={{ borderBottom: '1px solid var(--color-border)' }}>
                  <td style={{ padding: '10px 14px', fontFamily: 'var(--font-mono)', fontWeight: 600 }}>
                    <Link to={`/sales/customers/${customer.id}`}>{customer.code}</Link>
                  </td>
                  <td style={{ padding: '10px 14px', fontWeight: 500 }}>{customer.name}</td>
                  <td style={{ padding: '10px 14px', color: 'var(--color-text-muted)' }}>{customer.email || '-'}</td>
                  <td style={{ padding: '10px 14px', color: 'var(--color-text-muted)' }}>{customer.phone || '-'}</td>
                  <td style={{ padding: '10px 14px' }}>{customer.paymentTermsDays} days</td>
                  <td style={{ padding: '10px 14px' }}>
                    <span className="badge">
                      {customer.isActive ? 'Active' : 'Inactive'}
                    </span>
                  </td>
                  <td style={{ padding: '10px 14px', textAlign: 'right' }}>
                    <Link to={`/sales/customers/${customer.id}`} className="btn">
                      View
                    </Link>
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
