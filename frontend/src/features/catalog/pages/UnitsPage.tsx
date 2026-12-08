import React, { useState } from 'react';
import { UnitOfMeasureDto } from '../../../api/catalogTypes';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import {
  useCreateUnitMutation,
  useDeactivateUnitMutation,
  useUnitsQuery,
  useUpdateUnitMutation
} from '../hooks/useCatalogMetadata';

type ActiveFilter = 'all' | 'active' | 'inactive';

interface FormErrorState {
  heading?: string;
  message: string;
}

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

function parseFormError(error: unknown): FormErrorState {
  if (error instanceof ApiError) {
    if (error.status === 409) {
      return {
        heading: 'Precision Change Blocked (409 Conflict)',
        message: error.detail || error.title || error.message
      };
    }
    if (error.status === 400) {
      return {
        heading: 'Validation Error (400 Bad Request)',
        message: error.detail || error.title || error.message
      };
    }
    return {
      message: error.detail || error.title || error.message
    };
  }
  return {
    message: getErrorMessage(error)
  };
}

export function UnitsPage() {
  const [activeFilter, setActiveFilter] = useState<ActiveFilter>('active');
  const [page, setPage] = useState(1);
  const pageSize = 20;

  const [formOpen, setFormOpen] = useState(false);
  const [editingUnit, setEditingUnit] = useState<UnitOfMeasureDto | null>(null);
  const [name, setName] = useState('');
  const [abbreviation, setAbbreviation] = useState('');
  const [precision, setPrecision] = useState('2');
  const [formError, setFormError] = useState<FormErrorState | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [deactivatingId, setDeactivatingId] = useState<string | null>(null);

  const isActiveParam =
    activeFilter === 'all' ? undefined : activeFilter === 'active';

  const unitsQuery = useUnitsQuery({
    isActive: isActiveParam,
    page,
    pageSize
  });

  const createMutation = useCreateUnitMutation();
  const updateMutation = useUpdateUnitMutation();
  const deactivateMutation = useDeactivateUnitMutation();

  const handleFilterChange = (nextFilter: ActiveFilter) => {
    setActiveFilter(nextFilter);
    setPage(1);
  };

  const resetForm = () => {
    setEditingUnit(null);
    setName('');
    setAbbreviation('');
    setPrecision('2');
    setFormError(null);
  };

  const openCreateForm = () => {
    if (formOpen && !editingUnit) {
      resetForm();
      setFormOpen(false);
      return;
    }
    resetForm();
    setFormOpen(true);
  };

  const openEditForm = (unit: UnitOfMeasureDto) => {
    setEditingUnit(unit);
    setName(unit.name);
    setAbbreviation(unit.abbreviation);
    setPrecision(String(unit.precision));
    setFormError(null);
    setActionError(null);
    setFormOpen(true);
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setFormError(null);

    const trimmedName = name.trim();
    const trimmedAbbreviation = abbreviation.trim();
    const parsedPrecision = Number(precision);

    if (!trimmedName) {
      setFormError({ message: 'Unit name is required.' });
      return;
    }

    if (!trimmedAbbreviation) {
      setFormError({ message: 'Unit abbreviation is required.' });
      return;
    }

    if (
      precision.trim() === '' ||
      !Number.isInteger(parsedPrecision) ||
      parsedPrecision < 0 ||
      parsedPrecision > 6
    ) {
      setFormError({ message: 'Decimal precision must be a whole number between 0 and 6.' });
      return;
    }

    const payload = {
      name: trimmedName,
      abbreviation: trimmedAbbreviation,
      precision: parsedPrecision
    };

    try {
      if (editingUnit) {
        await updateMutation.mutateAsync({ id: editingUnit.id, req: payload });
      } else {
        await createMutation.mutateAsync(payload);
      }
      resetForm();
      setFormOpen(false);
    } catch (err) {
      setFormError(parseFormError(err));
    }
  };

  const handleDeactivate = async (unit: UnitOfMeasureDto) => {
    setActionError(null);
    if (!window.confirm(`Deactivate unit of measure "${unit.name}" (${unit.abbreviation})?`)) {
      return;
    }

    setDeactivatingId(unit.id);
    try {
      await deactivateMutation.mutateAsync(unit.id);
    } catch (err) {
      setActionError(getErrorMessage(err));
    } finally {
      setDeactivatingId(null);
    }
  };

  const isSaving = createMutation.isPending || updateMutation.isPending;
  const data = unitsQuery.data;
  const totalPages = data ? Math.max(1, Math.ceil(data.totalCount / data.pageSize)) : 1;

  return (
    <div>
      <PageHeader
        title="Units of Measure"
        subtitle="Manage measurement units and decimal precision rules for catalog products."
        actions={
          <PermissionGate permission="catalog.units.create">
            <button
              type="button"
              className="btn btn-primary"
              onClick={openCreateForm}
            >
              {formOpen && !editingUnit ? 'Close Form' : 'New Unit'}
            </button>
          </PermissionGate>
        }
      />

      {formOpen && (
        <PermissionGate
          permission={editingUnit ? 'catalog.units.update' : 'catalog.units.create'}
        >
          <div className="card" style={{ marginBottom: 20 }}>
            <h2 style={{ margin: '0 0 12px', fontSize: 16 }}>
              {editingUnit
                ? `Edit Unit: ${editingUnit.name} (${editingUnit.abbreviation})`
                : 'Create Unit of Measure'}
            </h2>

            {editingUnit && (
              <div
                role="note"
                style={{
                  marginBottom: 12,
                  padding: '10px 12px',
                  borderRadius: 'var(--radius-sm)',
                  border: '1px solid var(--color-border)',
                  background: 'var(--color-surface-muted)',
                  fontSize: 13
                }}
              >
                <strong>Precision Safeguard:</strong> Lowering decimal precision (currently{' '}
                <strong>{editingUnit.precision}</strong>) is blocked if any product using this unit
                has existing inventory stock with fractional quantities that exceed the new
                precision.
              </div>
            )}

            {formError && (
              <div className="alert-error" role="alert" style={{ marginBottom: 12 }}>
                {formError.heading && (
                  <div style={{ fontWeight: 600, marginBottom: 4 }}>{formError.heading}</div>
                )}
                <div>{formError.message}</div>
              </div>
            )}

            <form onSubmit={handleSubmit}>
              <div
                style={{
                  display: 'grid',
                  gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))',
                  gap: 12,
                  marginBottom: 14
                }}
              >
                <div>
                  <label htmlFor="uom-name" style={labelStyle}>
                    Name *
                  </label>
                  <input
                    id="uom-name"
                    type="text"
                    style={inputStyle}
                    value={name}
                    onChange={(e) => setName(e.target.value)}
                    placeholder="e.g. Kilogram"
                    required
                  />
                </div>
                <div>
                  <label htmlFor="uom-abbr" style={labelStyle}>
                    Abbreviation *
                  </label>
                  <input
                    id="uom-abbr"
                    type="text"
                    style={inputStyle}
                    value={abbreviation}
                    onChange={(e) => setAbbreviation(e.target.value)}
                    placeholder="e.g. kg"
                    required
                  />
                </div>
                <div>
                  <label htmlFor="uom-precision" style={labelStyle}>
                    Decimal Precision (0–6) *
                  </label>
                  <input
                    id="uom-precision"
                    type="number"
                    min={0}
                    max={6}
                    step={1}
                    style={inputStyle}
                    value={precision}
                    onChange={(e) => setPrecision(e.target.value)}
                    required
                  />
                </div>
              </div>
              <div style={{ display: 'flex', gap: 8 }}>
                <button
                  type="submit"
                  className="btn btn-primary"
                  disabled={isSaving}
                >
                  {isSaving
                    ? editingUnit
                      ? 'Saving...'
                      : 'Creating...'
                    : editingUnit
                      ? 'Save Changes'
                      : 'Create Unit'}
                </button>
                <button
                  type="button"
                  className="btn"
                  onClick={() => {
                    resetForm();
                    setFormOpen(false);
                  }}
                >
                  Cancel
                </button>
              </div>
            </form>
          </div>
        </PermissionGate>
      )}

      {actionError && (
        <div className="alert-error" role="alert" style={{ marginBottom: 16 }}>
          {actionError}
        </div>
      )}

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
              {data.totalCount} unit{data.totalCount === 1 ? '' : 's'}
            </span>
          )}
        </div>

        {unitsQuery.isLoading ? (
          <LoadingState label="Loading units of measure..." />
        ) : unitsQuery.isError ? (
          <ErrorState
            message={getErrorMessage(unitsQuery.error)}
            onRetry={() => void unitsQuery.refetch()}
          />
        ) : !data || data.items.length === 0 ? (
          <div style={{ padding: '20px 0', color: 'var(--color-text-muted)' }}>
            No units of measure found for the selected filter.
          </div>
        ) : (
          <>
            <div style={{ overflowX: 'auto' }}>
              <table style={{ width: '100%', borderCollapse: 'collapse', textAlign: 'left' }}>
                <thead>
                  <tr style={{ borderBottom: '1px solid var(--color-border)' }}>
                    <th style={{ padding: '10px 8px' }}>Name</th>
                    <th style={{ padding: '10px 8px' }}>Abbreviation</th>
                    <th style={{ padding: '10px 8px' }}>Decimal Precision</th>
                    <th style={{ padding: '10px 8px' }}>Status</th>
                    <th style={{ padding: '10px 8px' }}>Actions</th>
                  </tr>
                </thead>
                <tbody>
                  {data.items.map((unit) => (
                    <tr
                      key={unit.id}
                      style={{ borderBottom: '1px solid var(--color-border)' }}
                    >
                      <td style={{ padding: '10px 8px', fontWeight: 500 }}>{unit.name}</td>
                      <td style={{ padding: '10px 8px', fontFamily: 'var(--font-mono)' }}>
                        {unit.abbreviation}
                      </td>
                      <td style={{ padding: '10px 8px' }}>
                        <span className="badge">{unit.precision}</span>
                      </td>
                      <td style={{ padding: '10px 8px' }}>
                        <span
                          className="badge"
                          style={
                            unit.isActive
                              ? {
                                  background: 'var(--color-success-soft)',
                                  color: 'var(--color-success)'
                                }
                              : undefined
                          }
                        >
                          {unit.isActive ? 'Active' : 'Inactive'}
                        </span>
                      </td>
                      <td style={{ padding: '10px 8px' }}>
                        <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                          <PermissionGate permission="catalog.units.update">
                            <button
                              type="button"
                              className="btn"
                              style={{ padding: '4px 10px', fontSize: 13 }}
                              onClick={() => openEditForm(unit)}
                            >
                              Edit
                            </button>
                          </PermissionGate>
                          {unit.isActive && (
                            <PermissionGate permission="catalog.units.delete">
                              <button
                                type="button"
                                className="btn"
                                style={{
                                  padding: '4px 10px',
                                  fontSize: 13,
                                  color: 'var(--color-danger)',
                                  borderColor: '#fecaca'
                                }}
                                disabled={deactivatingId === unit.id}
                                onClick={() => void handleDeactivate(unit)}
                              >
                                {deactivatingId === unit.id ? 'Deactivating...' : 'Deactivate'}
                              </button>
                            </PermissionGate>
                          )}
                        </div>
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
