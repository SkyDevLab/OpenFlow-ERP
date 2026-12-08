import React, { useEffect, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { normalizePurchaseOrderStatus } from '../../../api/purchasingApi';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import { DocumentStatusBadge } from '../../../components/documents/DocumentStatusBadge';
import { formatCurrency } from '../../inventory/inventoryFormatters';
import {
  useActivateSupplierMutation,
  useDeactivateSupplierMutation,
  usePurchaseOrdersQuery,
  useSupplierQuery,
  useUpdateSupplierMutation
} from '../hooks/usePurchasing';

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

export function SupplierDetailPage() {
  const { id } = useParams<{ id: string }>();
  const supplierQuery = useSupplierQuery(id);
  const ordersQuery = usePurchaseOrdersQuery({ supplierId: id, page: 1, pageSize: 20 }, Boolean(id));

  const updateMutation = useUpdateSupplierMutation();
  const deactivateMutation = useDeactivateSupplierMutation();
  const activateMutation = useActivateSupplierMutation();

  const [editing, setEditing] = useState(false);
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
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  useEffect(() => {
    const s = supplierQuery.data;
    if (!s) return;
    setCode(s.code);
    setName(s.name);
    setContactName(s.contactName ?? '');
    setEmail(s.email ?? '');
    setPhone(s.phone ?? '');
    setTaxId(s.taxId ?? '');
    setAddress(s.address ?? '');
    setPaymentTermsDays(String(s.paymentTermsDays));
    setCurrencyCode(s.currencyCode);
    setNotes(s.notes ?? '');
  }, [supplierQuery.data]);

  if (supplierQuery.isLoading) {
    return <LoadingState label="Loading supplier details..." />;
  }

  if (supplierQuery.isError || !supplierQuery.data) {
    return (
      <ErrorState
        message={supplierQuery.isError ? getErrorMessage(supplierQuery.error) : 'Supplier not found.'}
        onRetry={() => void supplierQuery.refetch()}
      />
    );
  }

  const supplier = supplierQuery.data;

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    setErrorMsg(null);
    try {
      await updateMutation.mutateAsync({
        id: supplier.id,
        req: {
          code: code.trim(),
          name: name.trim(),
          contactName: contactName.trim() || null,
          email: email.trim() || null,
          phone: phone.trim() || null,
          taxId: taxId.trim() || null,
          address: address.trim() || null,
          paymentTermsDays: Number(paymentTermsDays) || 0,
          currencyCode: currencyCode.trim().toUpperCase() || 'USD',
          notes: notes.trim() || null
        }
      });
      setEditing(false);
    } catch (error) {
      setErrorMsg(getErrorMessage(error));
    }
  };

  const handleToggleActive = async () => {
    setErrorMsg(null);
    try {
      if (supplier.isActive) {
        await deactivateMutation.mutateAsync(supplier.id);
      } else {
        await activateMutation.mutateAsync(supplier.id);
      }
    } catch (error) {
      setErrorMsg(getErrorMessage(error));
    }
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader
        title={supplier.name}
        subtitle={`Supplier Code: ${supplier.code} · ${supplier.isActive ? 'Active' : 'Inactive'}`}
        actions={
          <>
            <Link to="/purchasing/suppliers" className="btn">
              Back to Suppliers
            </Link>
            <PermissionGate permission="purchasing.suppliers.manage">
              <button type="button" className="btn" onClick={() => setEditing((v) => !v)}>
                {editing ? 'Cancel Edit' : 'Edit'}
              </button>
              <button
                type="button"
                className="btn"
                onClick={() => void handleToggleActive()}
                disabled={deactivateMutation.isPending || activateMutation.isPending}
              >
                {supplier.isActive ? 'Deactivate' : 'Activate'}
              </button>
            </PermissionGate>
          </>
        }
      />

      {errorMsg && <div className="alert-error">{errorMsg}</div>}

      {editing ? (
        <form className="card" onSubmit={handleSave} style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))', gap: 12 }}>
            <div>
              <label style={labelStyle} htmlFor="sd-code">Code *</label>
              <input id="sd-code" style={inputStyle} value={code} onChange={(e) => setCode(e.target.value)} required />
            </div>
            <div>
              <label style={labelStyle} htmlFor="sd-name">Name *</label>
              <input id="sd-name" style={inputStyle} value={name} onChange={(e) => setName(e.target.value)} required />
            </div>
            <div>
              <label style={labelStyle} htmlFor="sd-contact">Contact Name</label>
              <input id="sd-contact" style={inputStyle} value={contactName} onChange={(e) => setContactName(e.target.value)} />
            </div>
            <div>
              <label style={labelStyle} htmlFor="sd-email">Email</label>
              <input id="sd-email" type="email" style={inputStyle} value={email} onChange={(e) => setEmail(e.target.value)} />
            </div>
            <div>
              <label style={labelStyle} htmlFor="sd-phone">Phone</label>
              <input id="sd-phone" style={inputStyle} value={phone} onChange={(e) => setPhone(e.target.value)} />
            </div>
            <div>
              <label style={labelStyle} htmlFor="sd-tax">Tax ID</label>
              <input id="sd-tax" style={inputStyle} value={taxId} onChange={(e) => setTaxId(e.target.value)} />
            </div>
            <div>
              <label style={labelStyle} htmlFor="sd-terms">Payment Terms (Days)</label>
              <input id="sd-terms" type="number" min={0} style={inputStyle} value={paymentTermsDays} onChange={(e) => setPaymentTermsDays(e.target.value)} />
            </div>
            <div>
              <label style={labelStyle} htmlFor="sd-curr">Currency</label>
              <input id="sd-curr" maxLength={3} style={inputStyle} value={currencyCode} onChange={(e) => setCurrencyCode(e.target.value.toUpperCase())} />
            </div>
          </div>
          <div>
            <label style={labelStyle} htmlFor="sd-addr">Address</label>
            <input id="sd-addr" style={inputStyle} value={address} onChange={(e) => setAddress(e.target.value)} />
          </div>
          <div>
            <label style={labelStyle} htmlFor="sd-notes">Notes</label>
            <input id="sd-notes" style={inputStyle} value={notes} onChange={(e) => setNotes(e.target.value)} />
          </div>
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
            <button type="submit" className="btn btn-primary" disabled={updateMutation.isPending}>
              {updateMutation.isPending ? 'Saving...' : 'Save Changes'}
            </button>
          </div>
        </form>
      ) : (
        <div className="card" style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))', gap: 14 }}>
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Contact</div>
            <div>{supplier.contactName || '—'}</div>
          </div>
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Email</div>
            <div>{supplier.email || '—'}</div>
          </div>
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Phone</div>
            <div>{supplier.phone || '—'}</div>
          </div>
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Tax ID</div>
            <div>{supplier.taxId || '—'}</div>
          </div>
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Payment Terms</div>
            <div>Net {supplier.paymentTermsDays} days</div>
          </div>
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Default Currency</div>
            <div>{supplier.currencyCode}</div>
          </div>
          <div style={{ gridColumn: '1 / -1' }}>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Address</div>
            <div>{supplier.address || '—'}</div>
          </div>
          {supplier.notes && (
            <div style={{ gridColumn: '1 / -1' }}>
              <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Notes</div>
              <div>{supplier.notes}</div>
            </div>
          )}
        </div>
      )}

      <div className="card" style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
          <h2 style={{ margin: 0, fontSize: 16 }}>Purchase Orders</h2>
          <Link to="/purchasing/orders" className="btn">
            View All Orders
          </Link>
        </div>
        {ordersQuery.isLoading ? (
          <LoadingState label="Loading supplier orders..." />
        ) : ordersQuery.isError ? (
          <ErrorState message={getErrorMessage(ordersQuery.error)} />
        ) : (ordersQuery.data?.items.length ?? 0) === 0 ? (
          <div style={{ color: 'var(--color-text-muted)' }}>No purchase orders for this supplier yet.</div>
        ) : (
          <table style={{ width: '100%', borderCollapse: 'collapse' }}>
            <thead>
              <tr style={{ borderBottom: '1px solid var(--color-border)', textAlign: 'left' }}>
                <th style={{ padding: '8px 10px' }}>Order #</th>
                <th style={{ padding: '8px 10px' }}>Order Date</th>
                <th style={{ padding: '8px 10px' }}>Status</th>
                <th style={{ padding: '8px 10px', textAlign: 'right' }}>Total</th>
              </tr>
            </thead>
            <tbody>
              {ordersQuery.data!.items.map((po) => (
                <tr key={po.id} style={{ borderBottom: '1px solid var(--color-border)' }}>
                  <td style={{ padding: '8px 10px', fontFamily: 'var(--font-mono)' }}>
                    <Link to={`/purchasing/orders/${po.id}`}>{po.orderNumber}</Link>
                  </td>
                  <td style={{ padding: '8px 10px' }}>{po.orderDate}</td>
                  <td style={{ padding: '8px 10px' }}>
                    <DocumentStatusBadge status={normalizePurchaseOrderStatus(po.status)} />
                  </td>
                  <td style={{ padding: '8px 10px', textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>
                    {formatCurrency(po.grandTotal, po.currencyCode)}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </div>
    </div>
  );
}
