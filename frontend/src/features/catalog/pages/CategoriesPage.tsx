import React, { useMemo, useState } from 'react';
import { CategoryDto } from '../../../api/catalogTypes';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import {
  useAllCategoriesLookupQuery,
  useCategoriesQuery,
  useCreateCategoryMutation,
  useDeactivateCategoryMutation,
  useUpdateCategoryMutation
} from '../hooks/useCatalogMetadata';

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

export function CategoriesPage() {
  const [activeFilter, setActiveFilter] = useState<ActiveFilter>('active');
  const [page, setPage] = useState(1);
  const pageSize = 20;

  const [formOpen, setFormOpen] = useState(false);
  const [editingCategory, setEditingCategory] = useState<CategoryDto | null>(null);
  const [name, setName] = useState('');
  const [description, setDescription] = useState('');
  const [parentCategoryId, setParentCategoryId] = useState('');
  const [formError, setFormError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [deactivatingId, setDeactivatingId] = useState<string | null>(null);

  const isActiveParam =
    activeFilter === 'all' ? undefined : activeFilter === 'active';

  const categoriesQuery = useCategoriesQuery({
    isActive: isActiveParam,
    page,
    pageSize
  });
  const lookupQuery = useAllCategoriesLookupQuery();

  const createMutation = useCreateCategoryMutation();
  const updateMutation = useUpdateCategoryMutation();
  const deactivateMutation = useDeactivateCategoryMutation();

  const categoryMap = useMemo(() => {
    const map = new Map<string, CategoryDto>();
    for (const item of lookupQuery.data?.items ?? []) {
      map.set(item.id, item);
    }
    for (const item of categoriesQuery.data?.items ?? []) {
      map.set(item.id, item);
    }
    return map;
  }, [lookupQuery.data?.items, categoriesQuery.data?.items]);

  const parentOptions = useMemo(() => {
    const items = Array.from(categoryMap.values());
    return items
      .filter((c) => {
        if (editingCategory && c.id === editingCategory.id) {
          return false;
        }
        return c.isActive || (editingCategory?.parentCategoryId === c.id);
      })
      .sort((a, b) => a.name.localeCompare(b.name));
  }, [categoryMap, editingCategory]);

  const handleFilterChange = (nextFilter: ActiveFilter) => {
    setActiveFilter(nextFilter);
    setPage(1);
  };

  const resetForm = () => {
    setEditingCategory(null);
    setName('');
    setDescription('');
    setParentCategoryId('');
    setFormError(null);
  };

  const openCreateForm = () => {
    if (formOpen && !editingCategory) {
      resetForm();
      setFormOpen(false);
      return;
    }
    resetForm();
    setFormOpen(true);
  };

  const openEditForm = (category: CategoryDto) => {
    setEditingCategory(category);
    setName(category.name);
    setDescription(category.description ?? '');
    setParentCategoryId(category.parentCategoryId ?? '');
    setFormError(null);
    setActionError(null);
    setFormOpen(true);
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setFormError(null);

    const trimmedName = name.trim();
    if (!trimmedName) {
      setFormError('Category name is required.');
      return;
    }

    if (editingCategory && parentCategoryId === editingCategory.id) {
      setFormError('A category cannot be its own parent.');
      return;
    }

    const payload = {
      name: trimmedName,
      description: description.trim() || null,
      parentCategoryId: parentCategoryId || null
    };

    try {
      if (editingCategory) {
        await updateMutation.mutateAsync({ id: editingCategory.id, req: payload });
      } else {
        await createMutation.mutateAsync(payload);
      }
      resetForm();
      setFormOpen(false);
    } catch (err) {
      setFormError(getErrorMessage(err));
    }
  };

  const handleDeactivate = async (category: CategoryDto) => {
    setActionError(null);
    if (!window.confirm(`Deactivate category "${category.name}"?`)) {
      return;
    }

    setDeactivatingId(category.id);
    try {
      await deactivateMutation.mutateAsync(category.id);
    } catch (err) {
      setActionError(getErrorMessage(err));
    } finally {
      setDeactivatingId(null);
    }
  };

  const isSaving = createMutation.isPending || updateMutation.isPending;
  const data = categoriesQuery.data;
  const totalPages = data ? Math.max(1, Math.ceil(data.totalCount / data.pageSize)) : 1;

  return (
    <div>
      <PageHeader
        title="Categories"
        subtitle="Organize catalog products into hierarchical categories."
        actions={
          <PermissionGate permission="catalog.categories.create">
            <button
              type="button"
              className="btn btn-primary"
              onClick={openCreateForm}
            >
              {formOpen && !editingCategory ? 'Close Form' : 'New Category'}
            </button>
          </PermissionGate>
        }
      />

      {formOpen && (
        <PermissionGate
          permission={
            editingCategory ? 'catalog.categories.update' : 'catalog.categories.create'
          }
        >
          <div className="card" style={{ marginBottom: 20 }}>
            <h2 style={{ margin: '0 0 12px', fontSize: 16 }}>
              {editingCategory ? `Edit Category: ${editingCategory.name}` : 'Create Category'}
            </h2>
            {formError && (
              <div className="alert-error" role="alert" style={{ marginBottom: 12 }}>
                {formError}
              </div>
            )}
            <form onSubmit={handleSubmit}>
              <div
                style={{
                  display: 'grid',
                  gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))',
                  gap: 12,
                  marginBottom: 12
                }}
              >
                <div>
                  <label htmlFor="cat-name" style={labelStyle}>
                    Name *
                  </label>
                  <input
                    id="cat-name"
                    type="text"
                    style={inputStyle}
                    value={name}
                    onChange={(e) => setName(e.target.value)}
                    placeholder="e.g. Raw Materials"
                    required
                  />
                </div>
                <div>
                  <label htmlFor="cat-parent" style={labelStyle}>
                    Parent Category
                  </label>
                  <select
                    id="cat-parent"
                    style={inputStyle}
                    value={parentCategoryId}
                    onChange={(e) => setParentCategoryId(e.target.value)}
                  >
                    <option value="">None (Top-level category)</option>
                    {parentOptions.map((option) => (
                      <option key={option.id} value={option.id}>
                        {option.name}
                        {!option.isActive ? ' (Inactive)' : ''}
                      </option>
                    ))}
                  </select>
                </div>
              </div>
              <div style={{ marginBottom: 14 }}>
                <label htmlFor="cat-description" style={labelStyle}>
                  Description
                </label>
                <input
                  id="cat-description"
                  type="text"
                  style={inputStyle}
                  value={description}
                  onChange={(e) => setDescription(e.target.value)}
                  placeholder="Optional category description"
                />
              </div>
              <div style={{ display: 'flex', gap: 8 }}>
                <button
                  type="submit"
                  className="btn btn-primary"
                  disabled={isSaving}
                >
                  {isSaving
                    ? editingCategory
                      ? 'Saving...'
                      : 'Creating...'
                    : editingCategory
                      ? 'Save Changes'
                      : 'Create Category'}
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
              {data.totalCount} categor{data.totalCount === 1 ? 'y' : 'ies'}
            </span>
          )}
        </div>

        {categoriesQuery.isLoading ? (
          <LoadingState label="Loading categories..." />
        ) : categoriesQuery.isError ? (
          <ErrorState
            message={getErrorMessage(categoriesQuery.error)}
            onRetry={() => void categoriesQuery.refetch()}
          />
        ) : !data || data.items.length === 0 ? (
          <div style={{ padding: '20px 0', color: 'var(--color-text-muted)' }}>
            No categories found for the selected filter.
          </div>
        ) : (
          <>
            <div style={{ overflowX: 'auto' }}>
              <table style={{ width: '100%', borderCollapse: 'collapse', textAlign: 'left' }}>
                <thead>
                  <tr style={{ borderBottom: '1px solid var(--color-border)' }}>
                    <th style={{ padding: '10px 8px' }}>Name</th>
                    <th style={{ padding: '10px 8px' }}>Parent Category</th>
                    <th style={{ padding: '10px 8px' }}>Description</th>
                    <th style={{ padding: '10px 8px' }}>Status</th>
                    <th style={{ padding: '10px 8px' }}>Actions</th>
                  </tr>
                </thead>
                <tbody>
                  {data.items.map((category) => {
                    const parent = category.parentCategoryId
                      ? categoryMap.get(category.parentCategoryId)
                      : undefined;

                    return (
                      <tr
                        key={category.id}
                        style={{ borderBottom: '1px solid var(--color-border)' }}
                      >
                        <td style={{ padding: '10px 8px', fontWeight: 500 }}>
                          {category.parentCategoryId ? (
                            <span style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
                              <span style={{ color: 'var(--color-text-muted)' }}>↳</span>
                              <span>{category.name}</span>
                            </span>
                          ) : (
                            category.name
                          )}
                        </td>
                        <td style={{ padding: '10px 8px' }}>
                          {category.parentCategoryId ? (
                            <span
                              className="badge"
                              style={{
                                background: 'var(--color-primary-soft)',
                                color: 'var(--color-primary)'
                              }}
                            >
                              {parent ? parent.name : category.parentCategoryId}
                            </span>
                          ) : (
                            <span style={{ color: 'var(--color-text-muted)', fontSize: 13 }}>
                              Top-level
                            </span>
                          )}
                        </td>
                        <td style={{ padding: '10px 8px', color: 'var(--color-text-muted)' }}>
                          {category.description || '-'}
                        </td>
                        <td style={{ padding: '10px 8px' }}>
                          <span
                            className="badge"
                            style={
                              category.isActive
                                ? {
                                    background: 'var(--color-success-soft)',
                                    color: 'var(--color-success)'
                                  }
                                : undefined
                            }
                          >
                            {category.isActive ? 'Active' : 'Inactive'}
                          </span>
                        </td>
                        <td style={{ padding: '10px 8px' }}>
                          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                            <PermissionGate permission="catalog.categories.update">
                              <button
                                type="button"
                                className="btn"
                                style={{ padding: '4px 10px', fontSize: 13 }}
                                onClick={() => openEditForm(category)}
                              >
                                Edit
                              </button>
                            </PermissionGate>
                            {category.isActive && (
                              <PermissionGate permission="catalog.categories.delete">
                                <button
                                  type="button"
                                  className="btn"
                                  style={{
                                    padding: '4px 10px',
                                    fontSize: 13,
                                    color: 'var(--color-danger)',
                                    borderColor: '#fecaca'
                                  }}
                                  disabled={deactivatingId === category.id}
                                  onClick={() => void handleDeactivate(category)}
                                >
                                  {deactivatingId === category.id
                                    ? 'Deactivating...'
                                    : 'Deactivate'}
                                </button>
                              </PermissionGate>
                            )}
                          </div>
                        </td>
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
