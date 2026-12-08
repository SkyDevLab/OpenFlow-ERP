import React, { useState } from 'react';
import { Link } from 'react-router-dom';
import { SupplierDto } from '../../../api/purchasingApi';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { EmptyState } from '../../../components/EmptyState';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import {
  useActivateSupplierMutation,
  useCreateSupplierMutation,
  useDeactivateSupplierMutation,
  useSuppliersQuery,
  useUpdateSupplierMutation
} from '../hooks/usePurchasing';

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

export function SuppliersPage() {
  const [searchInput, setSearchInput] = useState('');
  const [appliedSearch, setAppliedSearch] = useState('');
  const [activeFilter, setActiveFilter] = useState<ActiveFilter>('active');
  const [page, setPage] = useState(1);
  const pageSize = 20;

  const [formOpen, setFormOpen] = useState(false);
  const [editing, setEditing] = useState<SupplierDto | null>(null);
  const [code, setCode] = useState('');
  const [name, setName] = useState('');
  const [contactName, setContactName] = useState('');
  const [email, setEmail] = useState('');
  const [phone, setPhone] = useState('');
  const [taxId, setTaxId] = useState('');
  const [address, setAddress] = useState('');
  const [paymentTermsDays, setPaymentTermsDays] = useState('30');
  const [currencyCode, setCurrencyCode] = useState('USD');
  const [notes, setNotes] = useState('');
  const [formError, setFormError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  const isActiveParam = activeFilter === 'all' ? undefined : activeFilter === 'active';
  const suppliersQuery = useSuppliersQuery({
    search: appliedSearch || undefined,
    isActive: isActiveParam,
    page,
    pageSize
  });

  const createMutation = useCreateSupplierMutation();
  const updateMutation = useUpdateSupplierMutation();
  const deactivateMutation = useDeactivateSupplierMutation();
  const activateMutation = useActivateSupplierMutation();

  const resetForm = () => {
    setFormOpen(false);
    setEditing(null);
    setCode('');
    setName('');
    setContactName('');
    setEmail('');
    setPhone('');
    setTaxId('');
    setAddress('');
    setPaymentTermsDays('30');
    setCurrencyCode('USD');
    setNotes('');
    setFormError(null);
  };

  const openCreate = () => {
    resetForm();
    setFormOpen(true);
  };

  const openEdit = (supplier: SupplierDto) => {
    setEditing(supplier);
    setCode(supplier.code);
    setName(supplier.name);
    setContactName(supplier.contactName ?? '');
    setEmail(supplier.email ?? '');
    setPhone(supplier.phone ?? '');
    setTaxId(supplier.taxId ?? '');
    setAddress(supplier.address ?? '');
    setPaymentTermsDays(String(supplier.paymentTermsDays));
    setCurrencyCode(supplier.currencyCode);
    setNotes(supplier.notes ?? '');
    setFormError(null);
    setFormOpen(true);
  };

  const handleSearchSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    setAppliedSearch(searchInput);
    setPage(1);
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setFormError(null);

    if (!code.trim() || !name.trim()) {
      setFormError('Supplier code and name are required.');
      return;
    }

    const terms = Number(paymentTermsDays);
    if (!Number.isInteger(terms) || terms < 0) {
      setFormError('Payment terms days must be a non-negative integer.');
      return;
    }

    const payload = {
      code: code.trim(),
      name: name.trim(),
      contactName: contactName.trim() || null,
      email: email.trim() || null,
      phone: phone.trim() || null,
      taxId: taxId.trim() || null,
      address: address.trim() || null,
      paymentTermsDays: terms,
      currencyCode: currencyCode.trim().toUpperCase() || 'USD',
      notes: notes.trim() || null
    };

    try {
      if (editing) {
        await updateMutation.mutateAsync({ id: editing.id, req: payload });
      } else {
        await createMutation.mutateAsync(payload);
      }
      resetForm();
    } catch (error) {
      setFormError(getErrorMessage(error));
    }
  };

  const handleToggleActive = async (supplier: SupplierDto) => {
    setActionError(null);
    try {
      if (supplier.isActive) {
        await deactivateMutation.mutateAsync(supplier.id);
      } else {
        await activateMutation.mutateAsync(supplier.id);
      }
    } catch (error) {
      setActionError(getErrorMessage(error));
    }
  };

  const isSaving = createMutation.isPending || updateMutation.isPending;
  const totalCount = suppliersQuery.data?.totalCount ?? 0;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader
        title="Suppliers"
        subtitle="Manage vendor master records, payment terms, and currencies."
        actions={
          <PermissionGate permission="purchasing.suppliers.manage">
            <button type="button" className="btn btn-primary" onClick={openCreate}>
              New Supplier
            </button>
          </PermissionGate>
        }
      />

      {actionError && <div className="alert-error">{actionError}</div>}

      {formOpen && (
        <form className="card" onSubmit={handleSubmit} style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
          <div style={{ fontWeight: 600, fontSize: 16 }}>
            {editing ? `Edit Supplier: ${editing.name}` : 'Create Supplier'}
          </div>
          {formError && <div className="alert-error">{formError}</div>}

          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))', gap: 12 }}>
            <div>
              <label style={labelStyle} htmlFor="supplier-code">Code *</label>
              <input
                id="supplier-code"
                style={inputStyle}
                value={code}
                onChange={(e) => setCode(e.target.value)}
                placeholder="SUP-001"
                required
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="supplier-name">Name *</label>
              <input
                id="supplier-name"
                style={inputStyle}
                value={name}
                onChange={(e) => setName(e.target.value)}
                placeholder="Acme Supplies Inc."
                required
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="supplier-contact">Contact Name</label>
              <input
                id="supplier-contact"
                style={inputStyle}
                value={contactName}
                onChange={(e) => setContactName(e.target.value)}
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="supplier-email">Email</label>
              <input
                id="supplier-email"
                type="email"
                style={inputStyle}
                value={email}
                onChange={(e) => setEmail(e.target.value)}
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="supplier-phone">Phone</label>
              <input
                id="supplier-phone"
                style={inputStyle}
                value={phone}
                onChange={(e) => setPhone(e.target.value)}
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="supplier-tax">Tax ID</label>
              <input
                id="supplier-tax"
                style={inputStyle}
                value={taxId}
                onChange={(e) => setTaxId(e.target.value)}
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="supplier-terms">Payment Terms (Days)</label>
              <input
                id="supplier-terms"
                type="number"
                min={0}
                style={inputStyle}
                value={paymentTermsDays}
                onChange={(e) => setPaymentTermsDays(e.target.value)}
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="supplier-currency">Currency Code</label>
              <input
                id="supplier-currency"
                maxLength={3}
                style={inputStyle}
                value={currencyCode}
                onChange={(e) => setCurrencyCode(e.target.value.toUpperCase())}
              />
            </div>
          </div>

          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(260px, 1fr))', gap: 12 }}>
            <div>
              <label style={labelStyle} htmlFor="supplier-address">Address</label>
              <input
                id="supplier-address"
                style={inputStyle}
                value={address}
                onChange={(e) => setAddress(e.target.value)}
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="supplier-notes">Notes</label>
              <input
                id="supplier-notes"
                style={inputStyle}
                value={notes}
                onChange={(e) => setNotes(e.target.value)}
              />
            </div>
          </div>

          <div style={{ display: 'flex', gap: 8, justifyContent: 'flex-end' }}>
            <button type="button" className="btn" onClick={resetForm} disabled={isSaving}>
              Cancel
            </button>
            <button type="submit" className="btn btn-primary" disabled={isSaving}>
              {isSaving ? 'Saving...' : editing ? 'Save Changes' : 'Create Supplier'}
            </button>
          </div>
        </form>
      )}

      <div className="card" style={{ display: 'flex', gap: 12, flexWrap: 'wrap', alignItems: 'center' }}>
        <form onSubmit={handleSearchSubmit} style={{ display: 'flex', gap: 8, flex: '1 1 260px' }}>
          <input
            style={inputStyle}
            value={searchInput}
            onChange={(e) => setSearchInput(e.target.value)}
            placeholder="Search by code, name, or email..."
          />
          <button type="submit" className="btn">Search</button>
        </form>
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

      {suppliersQuery.isLoading ? (
        <LoadingState label="Loading suppliers..." />
      ) : suppliersQuery.isError ? (
        <ErrorState
          message={getErrorMessage(suppliersQuery.error)}
          onRetry={() => void suppliersQuery.refetch()}
        />
      ) : (suppliersQuery.data?.items.length ?? 0) === 0 ? (
        <EmptyState
          title="No suppliers found"
          description="Create a supplier or adjust your search filters."
        />
      ) : (
        <div className="card" style={{ padding: 0, overflowX: 'auto' }}>
          <table style={{ width: '100%', borderCollapse: 'collapse' }}>
            <thead>
              <tr style={{ borderBottom: '1px solid var(--color-border)', textAlign: 'left' }}>
                <th style={{ padding: '10px 14px' }}>Code</th>
                <th style={{ padding: '10px 14px' }}>Name</th>
                <th style={{ padding: '10px 14px' }}>Contact</th>
                <th style={{ padding: '10px 14px' }}>Terms</th>
                <th style={{ padding: '10px 14px' }}>Currency</th>
                <th style={{ padding: '10px 14px' }}>Status</th>
                <th style={{ padding: '10px 14px', textAlign: 'right' }}>Actions</th>
              </tr>
            </thead>
            <tbody>
              {suppliersQuery.data!.items.map((supplier) => (
                <tr key={supplier.id} style={{ borderBottom: '1px solid var(--color-border)' }}>
                  <td style={{ padding: '10px 14px', fontFamily: 'var(--font-mono)' }}>
                    <Link to={`/purchasing/suppliers/${supplier.id}`}>{supplier.code}</Link>
                  </td>
                  <td style={{ padding: '10px 14px', fontWeight: 500 }}>
                    <Link to={`/purchasing/suppliers/${supplier.id}`}>{supplier.name}</Link>
                  </td>
                  <td style={{ padding: '10px 14px', color: 'var(--color-text-muted)' }}>
                    {supplier.email || supplier.contactName || '—'}
                  </td>
                  <td style={{ padding: '10px 14px' }}>Net {supplier.paymentTermsDays}</td>
                  <td style={{ padding: '10px 14px' }}>{supplier.currencyCode}</td>
                  <td style={{ padding: '10px 14px' }}>
                    <span className="badge">{supplier.isActive ? 'Active' : 'Inactive'}</span>
                  </td>
                  <td style={{ padding: '10px 14px', textAlign: 'right' }}>
                    <PermissionGate permission="purchasing.suppliers.manage">
                      <div style={{ display: 'inline-flex', gap: 6 }}>
                        <button type="button" className="btn" onClick={() => openEdit(supplier)}>
                          Edit
                        </button>
                        <button
                          type="button"
                          className="btn"
                          onClick={() => void handleToggleActive(supplier)}
                          disabled={deactivateMutation.isPending || activateMutation.isPending}
                        >
                          {supplier.isActive ? 'Deactivate' : 'Activate'}
                        </button>
                      </div>
                    </PermissionGate>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>

          {totalPages > 1 && (
            <div
              style={{
                display: 'flex',
                justifyContent: 'space-between',
                alignItems: 'center',
                padding: '10px 14px'
              }}
            >
              <span style={{ color: 'var(--color-text-muted)', fontSize: 13 }}>
                Page {page} of {totalPages} ({totalCount} suppliers)
              </span>
              <div style={{ display: 'flex', gap: 6 }}>
                <button
                  type="button"
                  className="btn"
                  disabled={page <= 1}
                  onClick={() => setPage((p) => p - 1)}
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
