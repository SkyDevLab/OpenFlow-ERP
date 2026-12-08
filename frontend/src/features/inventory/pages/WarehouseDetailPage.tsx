import React, { useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { StorageLocationDto } from '../../../api/inventoryTypes';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import {
  useCreateLocationMutation,
  useDeactivateLocationMutation,
  useDeactivateWarehouseMutation,
  useStorageLocationsQuery,
  useUpdateLocationMutation,
  useUpdateWarehouseMutation,
  useWarehouseDetailQuery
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

export function WarehouseDetailPage() {
  const { warehouseId } = useParams<{ warehouseId: string }>();

  const warehouseQuery = useWarehouseDetailQuery(warehouseId);
  const updateWarehouseMutation = useUpdateWarehouseMutation();
  const deactivateWarehouseMutation = useDeactivateWarehouseMutation();

  const [isEditingWarehouse, setIsEditingWarehouse] = useState(false);
  const [whCode, setWhCode] = useState('');
  const [whName, setWhName] = useState('');
  const [whAddress, setWhAddress] = useState('');
  const [whDescription, setWhDescription] = useState('');
  const [whActionError, setWhActionError] = useState<string | null>(null);

  const [locFilter, setLocFilter] = useState<ActiveFilter>('active');
  const [locPage, setLocPage] = useState(1);
  const locPageSize = 20;

  const isActiveParam =
    locFilter === 'all' ? undefined : locFilter === 'active';

  const locationsQuery = useStorageLocationsQuery(warehouseId, {
    isActive: isActiveParam,
    page: locPage,
    pageSize: locPageSize
  });

  const createLocationMutation = useCreateLocationMutation(warehouseId ?? '');
  const updateLocationMutation = useUpdateLocationMutation(warehouseId ?? '');
  const deactivateLocationMutation = useDeactivateLocationMutation(warehouseId ?? '');

  const [showLocationForm, setShowLocationForm] = useState(false);
  const [editingLocation, setEditingLocation] = useState<StorageLocationDto | null>(null);
  const [locCode, setLocCode] = useState('');
  const [locName, setLocName] = useState('');
  const [locParentId, setLocParentId] = useState('');
  const [locError, setLocError] = useState<string | null>(null);

  if (!warehouseId) {
    return <ErrorState title="Invalid route" message="Warehouse ID is missing." />;
  }

  if (warehouseQuery.isLoading) {
    return <LoadingState label="Loading warehouse details..." />;
  }

  if (warehouseQuery.isError) {
    return (
      <ErrorState
        message={getErrorMessage(warehouseQuery.error)}
        onRetry={() => void warehouseQuery.refetch()}
      />
    );
  }

  const warehouse = warehouseQuery.data;
  if (!warehouse) {
    return <ErrorState title="Not found" message="Warehouse could not be found." />;
  }

  const startEditingWarehouse = () => {
    setWhCode(warehouse.code);
    setWhName(warehouse.name);
    setWhAddress(warehouse.address ?? '');
    setWhDescription(warehouse.description ?? '');
    setWhActionError(null);
    setIsEditingWarehouse(true);
  };

  const handleSaveWarehouse = async (e: React.FormEvent) => {
    e.preventDefault();
    setWhActionError(null);

    const trimmedCode = whCode.trim();
    const trimmedName = whName.trim();
    if (!trimmedCode || !trimmedName) {
      setWhActionError('Code and name are required.');
      return;
    }

    try {
      await updateWarehouseMutation.mutateAsync({
        id: warehouse.id,
        req: {
          code: trimmedCode,
          name: trimmedName,
          address: whAddress.trim() || null,
          description: whDescription.trim() || null
        }
      });
      setIsEditingWarehouse(false);
    } catch (err) {
      setWhActionError(getErrorMessage(err));
    }
  };

  const handleDeactivateWarehouse = async () => {
    if (!window.confirm(`Deactivate warehouse "${warehouse.name}" (${warehouse.code})?`)) {
      return;
    }
    setWhActionError(null);
    try {
      await deactivateWarehouseMutation.mutateAsync(warehouse.id);
    } catch (err) {
      setWhActionError(getErrorMessage(err));
    }
  };

  const openCreateLocationForm = () => {
    setEditingLocation(null);
    setLocCode('');
    setLocName('');
    setLocParentId('');
    setLocError(null);
    setShowLocationForm(true);
  };

  const openEditLocationForm = (loc: StorageLocationDto) => {
    setEditingLocation(loc);
    setLocCode(loc.code);
    setLocName(loc.name);
    setLocParentId(loc.parentLocationId ?? '');
    setLocError(null);
    setShowLocationForm(true);
  };

  const closeLocationForm = () => {
    setShowLocationForm(false);
    setEditingLocation(null);
    setLocCode('');
    setLocName('');
    setLocParentId('');
    setLocError(null);
  };

  const handleSaveLocation = async (e: React.FormEvent) => {
    e.preventDefault();
    setLocError(null);

    const trimmedCode = locCode.trim();
    const trimmedName = locName.trim();
    if (!trimmedCode || !trimmedName) {
      setLocError('Location code and name are required.');
      return;
    }

    const payload = {
      code: trimmedCode,
      name: trimmedName,
      parentLocationId: locParentId || null
    };

    try {
      if (editingLocation) {
        await updateLocationMutation.mutateAsync({
          id: editingLocation.id,
          req: payload
        });
      } else {
        await createLocationMutation.mutateAsync(payload);
      }
      closeLocationForm();
    } catch (err) {
      setLocError(getErrorMessage(err));
    }
  };

  const handleDeactivateLocation = async (loc: StorageLocationDto) => {
    if (!window.confirm(`Deactivate storage location "${loc.name}" (${loc.code})?`)) {
      return;
    }
    setLocError(null);
    try {
      await deactivateLocationMutation.mutateAsync(loc.id);
    } catch (err) {
      setLocError(getErrorMessage(err));
    }
  };

  const locData = locationsQuery.data;
  const locTotalPages = locData
    ? Math.max(1, Math.ceil(locData.totalCount / locData.pageSize))
    : 1;
  const locationById = new Map((locData?.items ?? []).map((l) => [l.id, l]));

  return (
    <div>
      <div style={{ marginBottom: 12 }}>
        <Link to="/inventory/warehouses">&larr; Back to Warehouses</Link>
      </div>

      <PageHeader
        title={`${warehouse.code} — ${warehouse.name}`}
        subtitle={warehouse.description || 'Warehouse details and storage locations'}
        actions={
          <PermissionGate permission="inventory.warehouses.manage">
            {!isEditingWarehouse && (
              <button type="button" className="btn" onClick={startEditingWarehouse}>
                Edit Warehouse
              </button>
            )}
            {warehouse.isActive && (
              <button
                type="button"
                className="btn"
                style={{ color: 'var(--color-danger)', borderColor: 'var(--color-danger)' }}
                disabled={deactivateWarehouseMutation.isPending}
                onClick={handleDeactivateWarehouse}
              >
                {deactivateWarehouseMutation.isPending ? 'Deactivating...' : 'Deactivate'}
              </button>
            )}
          </PermissionGate>
        }
      />

      {whActionError && (
        <div className="alert-error" role="alert" style={{ marginBottom: 16 }}>
          {whActionError}
        </div>
      )}

      <div className="card" style={{ marginBottom: 20 }}>
        {isEditingWarehouse ? (
          <form onSubmit={handleSaveWarehouse}>
            <h2 style={{ margin: '0 0 12px', fontSize: 16 }}>Edit Warehouse</h2>
            <div
              style={{
                display: 'grid',
                gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))',
                gap: 12,
                marginBottom: 12
              }}
            >
              <div>
                <label htmlFor="edit-wh-code" style={labelStyle}>
                  Code *
                </label>
                <input
                  id="edit-wh-code"
                  type="text"
                  style={inputStyle}
                  value={whCode}
                  onChange={(e) => setWhCode(e.target.value)}
                  required
                />
              </div>
              <div>
                <label htmlFor="edit-wh-name" style={labelStyle}>
                  Name *
                </label>
                <input
                  id="edit-wh-name"
                  type="text"
                  style={inputStyle}
                  value={whName}
                  onChange={(e) => setWhName(e.target.value)}
                  required
                />
              </div>
              <div>
                <label htmlFor="edit-wh-address" style={labelStyle}>
                  Address
                </label>
                <input
                  id="edit-wh-address"
                  type="text"
                  style={inputStyle}
                  value={whAddress}
                  onChange={(e) => setWhAddress(e.target.value)}
                />
              </div>
            </div>
            <div style={{ marginBottom: 14 }}>
              <label htmlFor="edit-wh-description" style={labelStyle}>
                Description
              </label>
              <input
                id="edit-wh-description"
                type="text"
                style={inputStyle}
                value={whDescription}
                onChange={(e) => setWhDescription(e.target.value)}
              />
            </div>
            <div style={{ display: 'flex', gap: 8 }}>
              <button
                type="submit"
                className="btn btn-primary"
                disabled={updateWarehouseMutation.isPending}
              >
                {updateWarehouseMutation.isPending ? 'Saving...' : 'Save Changes'}
              </button>
              <button
                type="button"
                className="btn"
                onClick={() => setIsEditingWarehouse(false)}
              >
                Cancel
              </button>
            </div>
          </form>
        ) : (
          <div
            style={{
              display: 'grid',
              gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))',
              gap: 16
            }}
          >
            <div>
              <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Status</div>
              <div style={{ marginTop: 4 }}>
                <span
                  className="badge"
                  style={
                    warehouse.isActive
                      ? {
                          background: 'var(--color-success-soft)',
                          color: 'var(--color-success)'
                        }
                      : undefined
                  }
                >
                  {warehouse.isActive ? 'Active' : 'Inactive'}
                </span>
              </div>
            </div>
            <div>
              <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Address</div>
              <div style={{ marginTop: 4 }}>{warehouse.address || '-'}</div>
            </div>
            <div>
              <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Created</div>
              <div style={{ marginTop: 4 }}>{formatDateTime(warehouse.createdAtUtc)}</div>
            </div>
            <div>
              <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Last Updated</div>
              <div style={{ marginTop: 4 }}>{formatDateTime(warehouse.updatedAtUtc)}</div>
            </div>
          </div>
        )}
      </div>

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
          <h2 style={{ margin: 0, fontSize: 16 }}>Storage Locations</h2>
          <div style={{ display: 'flex', gap: 8, alignItems: 'center', flexWrap: 'wrap' }}>
            {(['active', 'inactive', 'all'] as ActiveFilter[]).map((filter) => (
              <button
                key={filter}
                type="button"
                className={`btn${locFilter === filter ? ' btn-primary' : ''}`}
                style={{ padding: '5px 10px', fontSize: 13 }}
                onClick={() => {
                  setLocFilter(filter);
                  setLocPage(1);
                }}
              >
                {filter === 'active'
                  ? 'Active'
                  : filter === 'inactive'
                    ? 'Inactive'
                    : 'All'}
              </button>
            ))}
            <PermissionGate permission="inventory.warehouses.manage">
              <button
                type="button"
                className="btn btn-primary"
                onClick={openCreateLocationForm}
              >
                New Location
              </button>
            </PermissionGate>
          </div>
        </div>

        {locError && (
          <div className="alert-error" role="alert" style={{ marginBottom: 12 }}>
            {locError}
          </div>
        )}

        <PermissionGate permission="inventory.warehouses.manage">
          {showLocationForm && (
            <form
              onSubmit={handleSaveLocation}
              style={{
                padding: 14,
                marginBottom: 16,
                background: 'var(--color-surface-muted)',
                borderRadius: 'var(--radius-sm)',
                border: '1px solid var(--color-border)'
              }}
            >
              <h3 style={{ margin: '0 0 10px', fontSize: 14 }}>
                {editingLocation ? `Edit Location (${editingLocation.code})` : 'Add Storage Location'}
              </h3>
              <div
                style={{
                  display: 'grid',
                  gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))',
                  gap: 12,
                  marginBottom: 12
                }}
              >
                <div>
                  <label htmlFor="loc-code" style={labelStyle}>
                    Code *
                  </label>
                  <input
                    id="loc-code"
                    type="text"
                    style={inputStyle}
                    value={locCode}
                    onChange={(e) => setLocCode(e.target.value)}
                    placeholder="e.g. A-01-01"
                    required
                  />
                </div>
                <div>
                  <label htmlFor="loc-name" style={labelStyle}>
                    Name *
                  </label>
                  <input
                    id="loc-name"
                    type="text"
                    style={inputStyle}
                    value={locName}
                    onChange={(e) => setLocName(e.target.value)}
                    placeholder="e.g. Aisle A Rack 1"
                    required
                  />
                </div>
                <div>
                  <label htmlFor="loc-parent" style={labelStyle}>
                    Parent Location
                  </label>
                  <select
                    id="loc-parent"
                    style={inputStyle}
                    value={locParentId}
                    onChange={(e) => setLocParentId(e.target.value)}
                  >
                    <option value="">None (top-level)</option>
                    {(locData?.items ?? [])
                      .filter((l) => l.id !== editingLocation?.id)
                      .map((l) => (
                        <option key={l.id} value={l.id}>
                          {l.code} — {l.name}
                        </option>
                      ))}
                  </select>
                </div>
              </div>
              <div style={{ display: 'flex', gap: 8 }}>
                <button
                  type="submit"
                  className="btn btn-primary"
                  disabled={
                    createLocationMutation.isPending || updateLocationMutation.isPending
                  }
                >
                  {createLocationMutation.isPending || updateLocationMutation.isPending
                    ? 'Saving...'
                    : editingLocation
                      ? 'Save Location'
                      : 'Create Location'}
                </button>
                <button type="button" className="btn" onClick={closeLocationForm}>
                  Cancel
                </button>
              </div>
            </form>
          )}
        </PermissionGate>

        {locationsQuery.isLoading ? (
          <LoadingState label="Loading storage locations..." />
        ) : locationsQuery.isError ? (
          <ErrorState
            message={getErrorMessage(locationsQuery.error)}
            onRetry={() => void locationsQuery.refetch()}
          />
        ) : !locData || locData.items.length === 0 ? (
          <div style={{ padding: '16px 0', color: 'var(--color-text-muted)' }}>
            No storage locations found for this warehouse.
          </div>
        ) : (
          <>
            <div style={{ overflowX: 'auto' }}>
              <table style={{ width: '100%', borderCollapse: 'collapse', textAlign: 'left' }}>
                <thead>
                  <tr style={{ borderBottom: '1px solid var(--color-border)' }}>
                    <th style={{ padding: '10px 8px' }}>Code</th>
                    <th style={{ padding: '10px 8px' }}>Name</th>
                    <th style={{ padding: '10px 8px' }}>Parent</th>
                    <th style={{ padding: '10px 8px' }}>Status</th>
                    <th style={{ padding: '10px 8px' }}>Created</th>
                    <PermissionGate permission="inventory.warehouses.manage">
                      <th style={{ padding: '10px 8px' }}>Actions</th>
                    </PermissionGate>
                  </tr>
                </thead>
                <tbody>
                  {locData.items.map((loc) => {
                    const parent = loc.parentLocationId
                      ? locationById.get(loc.parentLocationId)
                      : undefined;
                    return (
                      <tr
                        key={loc.id}
                        style={{ borderBottom: '1px solid var(--color-border)' }}
                      >
                        <td style={{ padding: '10px 8px', fontFamily: 'var(--font-mono)' }}>
                          {loc.code}
                        </td>
                        <td style={{ padding: '10px 8px', fontWeight: 500 }}>{loc.name}</td>
                        <td style={{ padding: '10px 8px', color: 'var(--color-text-muted)' }}>
                          {parent
                            ? `${parent.code} — ${parent.name}`
                            : loc.parentLocationId || '-'}
                        </td>
                        <td style={{ padding: '10px 8px' }}>
                          <span
                            className="badge"
                            style={
                              loc.isActive
                                ? {
                                    background: 'var(--color-success-soft)',
                                    color: 'var(--color-success)'
                                  }
                                : undefined
                            }
                          >
                            {loc.isActive ? 'Active' : 'Inactive'}
                          </span>
                        </td>
                        <td style={{ padding: '10px 8px', color: 'var(--color-text-muted)' }}>
                          {formatDateTime(loc.createdAtUtc)}
                        </td>
                        <PermissionGate permission="inventory.warehouses.manage">
                          <td style={{ padding: '10px 8px' }}>
                            <div style={{ display: 'flex', gap: 8 }}>
                              <button
                                type="button"
                                className="btn"
                                style={{ padding: '4px 10px', fontSize: 12 }}
                                onClick={() => openEditLocationForm(loc)}
                              >
                                Edit
                              </button>
                              {loc.isActive && (
                                <button
                                  type="button"
                                  className="btn"
                                  style={{
                                    padding: '4px 10px',
                                    fontSize: 12,
                                    color: 'var(--color-danger)',
                                    borderColor: 'var(--color-danger)'
                                  }}
                                  disabled={deactivateLocationMutation.isPending}
                                  onClick={() => handleDeactivateLocation(loc)}
                                >
                                  Deactivate
                                </button>
                              )}
                            </div>
                          </td>
                        </PermissionGate>
                      </tr>
                    );
                  })}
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
                Page {locData.page} of {locTotalPages} ({locData.totalCount} total)
              </span>
              <div style={{ display: 'flex', gap: 8 }}>
                <button
                  type="button"
                  className="btn"
                  disabled={locPage <= 1}
                  onClick={() => setLocPage((p) => Math.max(1, p - 1))}
                >
                  Previous
                </button>
                <button
                  type="button"
                  className="btn"
                  disabled={locPage >= locTotalPages}
                  onClick={() => setLocPage((p) => p + 1)}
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
