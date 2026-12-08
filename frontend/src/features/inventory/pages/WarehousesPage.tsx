import React, { useState } from 'react';
import { Link } from 'react-router-dom';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import {
  useCreateWarehouseMutation,
  useWarehousesQuery
} from '../hooks/useWarehousesAndTransfers';
import { formatDateTime } from '../inventoryFormatters';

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

export function WarehousesPage() {
  const [activeFilter, setActiveFilter] = useState<ActiveFilter>('active');
  const [page, setPage] = useState(1);
  const pageSize = 20;

  const [showCreateForm, setShowCreateForm] = useState(false);
  const [code, setCode] = useState('');
  const [name, setName] = useState('');
  const [address, setAddress] = useState('');
  const [description, setDescription] = useState('');
  const [formError, setFormError] = useState<string | null>(null);

  const isActiveParam =
    activeFilter === 'all' ? undefined : activeFilter === 'active';

  const warehousesQuery = useWarehousesQuery({
    isActive: isActiveParam,
    page,
    pageSize
  });

  const createMutation = useCreateWarehouseMutation();

  const handleFilterChange = (nextFilter: ActiveFilter) => {
    setActiveFilter(nextFilter);
    setPage(1);
  };

  const resetForm = () => {
    setCode('');
    setName('');
    setAddress('');
    setDescription('');
    setFormError(null);
  };

  const handleCreateSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setFormError(null);

    const trimmedCode = code.trim();
    const trimmedName = name.trim();
    if (!trimmedCode || !trimmedName) {
      setFormError('Warehouse code and name are required.');
      return;
    }

    try {
      await createMutation.mutateAsync({
        code: trimmedCode,
        name: trimmedName,
        address: address.trim() || null,
        description: description.trim() || null
      });
      resetForm();
      setShowCreateForm(false);
    } catch (err) {
      setFormError(getErrorMessage(err));
    }
  };

  const data = warehousesQuery.data;
  const totalPages = data ? Math.max(1, Math.ceil(data.totalCount / data.pageSize)) : 1;

  return (
    <div>
      <PageHeader
        title="Warehouses"
        subtitle="Manage inventory warehouses and inspect their storage locations."
        actions={
          <PermissionGate permission="inventory.warehouses.manage">
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => {
                setShowCreateForm((prev) => !prev);
                setFormError(null);
              }}
            >
              {showCreateForm ? 'Close Form' : 'New Warehouse'}
            </button>
          </PermissionGate>
        }
      />

      <PermissionGate permission="inventory.warehouses.manage">
        {showCreateForm && (
          <div className="card" style={{ marginBottom: 20 }}>
            <h2 style={{ margin: '0 0 12px', fontSize: 16 }}>Create Warehouse</h2>
            {formError && (
              <div className="alert-error" role="alert" style={{ marginBottom: 12 }}>
                {formError}
              </div>
            )}
            <form onSubmit={handleCreateSubmit}>
              <div
                style={{
                  display: 'grid',
                  gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))',
                  gap: 12,
                  marginBottom: 12
                }}
              >
                <div>
                  <label htmlFor="wh-code" style={labelStyle}>
                    Code *
                  </label>
                  <input
                    id="wh-code"
                    type="text"
                    style={inputStyle}
                    value={code}
                    onChange={(e) => setCode(e.target.value)}
                    placeholder="e.g. WH-MAIN"
                    required
                  />
                </div>
                <div>
                  <label htmlFor="wh-name" style={labelStyle}>
                    Name *
                  </label>
                  <input
                    id="wh-name"
                    type="text"
                    style={inputStyle}
                    value={name}
                    onChange={(e) => setName(e.target.value)}
                    placeholder="e.g. Main Distribution Center"
                    required
                  />
                </div>
                <div>
                  <label htmlFor="wh-address" style={labelStyle}>
                    Address
                  </label>
                  <input
                    id="wh-address"
                    type="text"
                    style={inputStyle}
                    value={address}
                    onChange={(e) => setAddress(e.target.value)}
                    placeholder="Optional street address"
                  />
                </div>
              </div>
              <div style={{ marginBottom: 14 }}>
                <label htmlFor="wh-description" style={labelStyle}>
                  Description
                </label>
                <input
                  id="wh-description"
                  type="text"
                  style={inputStyle}
                  value={description}
                  onChange={(e) => setDescription(e.target.value)}
                  placeholder="Optional warehouse notes"
                />
              </div>
              <div style={{ display: 'flex', gap: 8 }}>
                <button
                  type="submit"
                  className="btn btn-primary"
                  disabled={createMutation.isPending}
                >
                  {createMutation.isPending ? 'Creating...' : 'Create Warehouse'}
                </button>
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
            </form>
          </div>
        )}
      </PermissionGate>

      <div className="card">
        <div
          style={{
            display: 'flex',
            justifyContent: 'space-between',
            alignItems: 'center',
            gap: 12,
            marginBottom: 16,
            flexWrap: 'wrap'
          }}
        >
          <div style={{ display: 'flex', gap: 8, alignItems: 'center' }}>
            <span style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>Status:</span>
            {(['active', 'inactive', 'all'] as ActiveFilter[]).map((filter) => (
              <button
                key={filter}
                type="button"
                className={`btn${activeFilter === filter ? ' btn-primary' : ''}`}
                style={{ padding: '5px 10px', fontSize: 13 }}
                onClick={() => handleFilterChange(filter)}
              >
                {filter === 'active'
                  ? 'Active'
                  : filter === 'inactive'
                    ? 'Inactive'
                    : 'All'}
              </button>
            ))}
          </div>
          {data && (
            <span style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>
              {data.totalCount} warehouse{data.totalCount === 1 ? '' : 's'}
            </span>
          )}
        </div>

        {warehousesQuery.isLoading ? (
          <LoadingState label="Loading warehouses..." />
        ) : warehousesQuery.isError ? (
          <ErrorState
            message={getErrorMessage(warehousesQuery.error)}
            onRetry={() => void warehousesQuery.refetch()}
          />
        ) : !data || data.items.length === 0 ? (
          <div style={{ padding: '20px 0', color: 'var(--color-text-muted)' }}>
            No warehouses found for the selected filter.
          </div>
        ) : (
          <>
            <div style={{ overflowX: 'auto' }}>
              <table style={{ width: '100%', borderCollapse: 'collapse', textAlign: 'left' }}>
                <thead>
                  <tr style={{ borderBottom: '1px solid var(--color-border)' }}>
                    <th style={{ padding: '10px 8px' }}>Code</th>
                    <th style={{ padding: '10px 8px' }}>Name</th>
                    <th style={{ padding: '10px 8px' }}>Address</th>
                    <th style={{ padding: '10px 8px' }}>Status</th>
                    <th style={{ padding: '10px 8px' }}>Created</th>
                    <th style={{ padding: '10px 8px' }}>Actions</th>
                  </tr>
                </thead>
                <tbody>
                  {data.items.map((w) => (
                    <tr
                      key={w.id}
                      style={{ borderBottom: '1px solid var(--color-border)' }}
                    >
                      <td style={{ padding: '10px 8px', fontFamily: 'var(--font-mono)' }}>
                        <Link to={`/inventory/warehouses/${w.id}`}>{w.code}</Link>
                      </td>
                      <td style={{ padding: '10px 8px', fontWeight: 500 }}>
                        <Link to={`/inventory/warehouses/${w.id}`}>{w.name}</Link>
                      </td>
                      <td style={{ padding: '10px 8px', color: 'var(--color-text-muted)' }}>
                        {w.address || '-'}
                      </td>
                      <td style={{ padding: '10px 8px' }}>
                        <span
                          className="badge"
                          style={
                            w.isActive
                              ? {
                                  background: 'var(--color-success-soft)',
                                  color: 'var(--color-success)'
                                }
                              : undefined
                          }
                        >
                          {w.isActive ? 'Active' : 'Inactive'}
                        </span>
                      </td>
                      <td style={{ padding: '10px 8px', color: 'var(--color-text-muted)' }}>
                        {formatDateTime(w.createdAtUtc)}
                      </td>
                      <td style={{ padding: '10px 8px' }}>
                        <Link to={`/inventory/warehouses/${w.id}`}>Manage</Link>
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
                marginTop: 16
              }}
            >
              <span style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>
                Page {data.page} of {totalPages}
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
