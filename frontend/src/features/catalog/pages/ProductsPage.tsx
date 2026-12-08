import React, { useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { CatalogProductDto, UnitOfMeasureDto } from '../../../api/catalogTypes';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { usePermission } from '../../../auth/usePermission';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import { formatDateTime } from '../../inventory/inventoryFormatters';
import {
  useCatalogCategoriesQuery,
  useCatalogProductsQuery,
  useCatalogUnitsQuery,
  useCreateCatalogProductMutation,
  useDeactivateCatalogProductMutation,
  useUpdateCatalogProductMutation
} from '../hooks/useCatalogProducts';

type ActiveFilter = 'all' | 'active' | 'inactive';
type SortField = 'sku' | 'name' | 'status';
type SortDirection = 'asc' | 'desc';

const PAGE_SIZE = 20;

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

const thStyle: React.CSSProperties = {
  textAlign: 'left',
  padding: '10px 8px',
  borderBottom: '1px solid var(--color-border)',
  fontSize: 12,
  fontWeight: 600,
  color: 'var(--color-text-muted)',
  whiteSpace: 'nowrap'
};

const tdStyle: React.CSSProperties = {
  padding: '10px 8px',
  borderBottom: '1px solid var(--color-border)',
  verticalAlign: 'middle'
};

function getProductErrorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    if (error.status === 409) {
      return `SKU conflict: ${error.detail || error.title || 'A product with this SKU already exists.'}`;
    }
    return error.detail || error.title || error.message;
  }
  if (error instanceof Error) {
    return error.message;
  }
  return 'An unexpected error occurred.';
}

function validateProductForm(fields: {
  sku: string;
  name: string;
  categoryId: string;
  unitOfMeasureId: string;
}): string | null {
  if (!fields.sku.trim()) {
    return 'SKU is required.';
  }
  if (!fields.name.trim()) {
    return 'Product name is required.';
  }
  if (!fields.categoryId) {
    return 'Category is required.';
  }
  if (!fields.unitOfMeasureId) {
    return 'Unit of Measure is required.';
  }
  return null;
}

export function ProductsPage() {
  const { hasPermission } = usePermission();
  const canReadCategories = hasPermission('catalog.categories.read');
  const canReadUnits = hasPermission('catalog.units.read');
  const canReadInventoryStock = hasPermission('inventory.stock.read');

  const [searchInput, setSearchInput] = useState('');
  const [debouncedSearch, setDebouncedSearch] = useState('');
  const [categoryFilter, setCategoryFilter] = useState('');
  const [activeFilter, setActiveFilter] = useState<ActiveFilter>('active');
  const [sortField, setSortField] = useState<SortField>('sku');
  const [sortDirection, setSortDirection] = useState<SortDirection>('asc');
  const [page, setPage] = useState(1);

  const [showCreateForm, setShowCreateForm] = useState(false);
  const [createSku, setCreateSku] = useState('');
  const [createName, setCreateName] = useState('');
  const [createDescription, setCreateDescription] = useState('');
  const [createCategoryId, setCreateCategoryId] = useState('');
  const [createUnitId, setCreateUnitId] = useState('');
  const [createError, setCreateError] = useState<string | null>(null);

  const [editingProduct, setEditingProduct] = useState<CatalogProductDto | null>(null);
  const [editSku, setEditSku] = useState('');
  const [editName, setEditName] = useState('');
  const [editDescription, setEditDescription] = useState('');
  const [editCategoryId, setEditCategoryId] = useState('');
  const [editUnitId, setEditUnitId] = useState('');
  const [editError, setEditError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  useEffect(() => {
    const timer = window.setTimeout(() => {
      setDebouncedSearch(searchInput.trim());
      setPage(1);
    }, 300);
    return () => window.clearTimeout(timer);
  }, [searchInput]);

  const isActiveParam =
    activeFilter === 'all' ? undefined : activeFilter === 'active';

  const productsQuery = useCatalogProductsQuery({
    search: debouncedSearch || undefined,
    categoryId: categoryFilter || undefined,
    isActive: isActiveParam,
    page,
    pageSize: PAGE_SIZE
  });

  const categoriesQuery = useCatalogCategoriesQuery(canReadCategories);
  const unitsQuery = useCatalogUnitsQuery(canReadUnits);

  const createMutation = useCreateCatalogProductMutation();
  const updateMutation = useUpdateCatalogProductMutation();
  const deactivateMutation = useDeactivateCatalogProductMutation();

  const categories = categoriesQuery.data?.items ?? [];
  const units = unitsQuery.data?.items ?? [];

  const categoryNameById = useMemo(() => {
    const map = new Map<string, string>();
    for (const c of categories) {
      map.set(c.id, c.name);
    }
    return map;
  }, [categories]);

  const unitById = useMemo(() => {
    const map = new Map<string, UnitOfMeasureDto>();
    for (const u of units) {
      map.set(u.id, u);
    }
    return map;
  }, [units]);

  const sortedItems = useMemo(() => {
    const items = productsQuery.data?.items ?? [];
    const copy = [...items];
    const dir = sortDirection === 'asc' ? 1 : -1;
    copy.sort((a, b) => {
      if (sortField === 'sku') {
        return a.sku.localeCompare(b.sku) * dir;
      }
      if (sortField === 'name') {
        return a.name.localeCompare(b.name) * dir;
      }
      return (Number(a.isActive) - Number(b.isActive)) * dir;
    });
    return copy;
  }, [productsQuery.data?.items, sortField, sortDirection]);

  const handleSortHeaderClick = (field: SortField) => {
    if (sortField === field) {
      setSortDirection((prev) => (prev === 'asc' ? 'desc' : 'asc'));
    } else {
      setSortField(field);
      setSortDirection('asc');
    }
  };

  const renderSortIndicator = (field: SortField) => {
    if (sortField !== field) {
      return null;
    }
    return sortDirection === 'asc' ? ' ▲' : ' ▼';
  };

  const resetCreateForm = () => {
    setCreateSku('');
    setCreateName('');
    setCreateDescription('');
    setCreateCategoryId('');
    setCreateUnitId('');
    setCreateError(null);
  };

  const handleCreateSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setCreateError(null);

    const validationError = validateProductForm({
      sku: createSku,
      name: createName,
      categoryId: createCategoryId,
      unitOfMeasureId: createUnitId
    });
    if (validationError) {
      setCreateError(validationError);
      return;
    }

    try {
      await createMutation.mutateAsync({
        sku: createSku.trim(),
        name: createName.trim(),
        description: createDescription.trim() || null,
        categoryId: createCategoryId,
        unitOfMeasureId: createUnitId
      });
      resetCreateForm();
      setShowCreateForm(false);
    } catch (err) {
      setCreateError(getProductErrorMessage(err));
    }
  };

  const openEditModal = (product: CatalogProductDto) => {
    setEditingProduct(product);
    setEditSku(product.sku);
    setEditName(product.name);
    setEditDescription(product.description ?? '');
    setEditCategoryId(product.categoryId);
    setEditUnitId(product.unitOfMeasureId);
    setEditError(null);
  };

  const closeEditModal = () => {
    setEditingProduct(null);
    setEditError(null);
  };

  const handleEditSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!editingProduct) {
      return;
    }
    setEditError(null);

    const validationError = validateProductForm({
      sku: editSku,
      name: editName,
      categoryId: editCategoryId,
      unitOfMeasureId: editUnitId
    });
    if (validationError) {
      setEditError(validationError);
      return;
    }

    try {
      await updateMutation.mutateAsync({
        id: editingProduct.id,
        req: {
          sku: editSku.trim(),
          name: editName.trim(),
          description: editDescription.trim() || null,
          categoryId: editCategoryId,
          unitOfMeasureId: editUnitId
        }
      });
      closeEditModal();
    } catch (err) {
      setEditError(getProductErrorMessage(err));
    }
  };

  const handleDeactivate = async (product: CatalogProductDto) => {
    if (!window.confirm(`Deactivate product "${product.name}" (${product.sku})?`)) {
      return;
    }
    setActionError(null);
    try {
      await deactivateMutation.mutateAsync(product.id);
    } catch (err) {
      setActionError(getProductErrorMessage(err));
    }
  };

  const data = productsQuery.data;
  const totalPages = data ? Math.max(1, Math.ceil(data.totalCount / data.pageSize)) : 1;

  return (
    <div>
      <PageHeader
        title="Products"
        subtitle="Manage catalog products, SKUs, categories, and units of measure."
        actions={
          <PermissionGate permission="catalog.products.create">
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => {
                setShowCreateForm((prev) => !prev);
                setCreateError(null);
              }}
            >
              {showCreateForm ? 'Close Form' : 'New Product'}
            </button>
          </PermissionGate>
        }
      />

      <PermissionGate permission="catalog.products.create">
        {showCreateForm && (
          <div className="card" style={{ marginBottom: 20 }}>
            <h2 style={{ margin: '0 0 12px', fontSize: 16 }}>Create Product</h2>
            {createError && (
              <div className="alert-error" role="alert" style={{ marginBottom: 12 }}>
                {createError}
              </div>
            )}
            <form onSubmit={handleCreateSubmit} noValidate>
              <div
                style={{
                  display: 'grid',
                  gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))',
                  gap: 12,
                  marginBottom: 12
                }}
              >
                <div>
                  <label htmlFor="create-product-sku" style={labelStyle}>
                    SKU *
                  </label>
                  <input
                    id="create-product-sku"
                    type="text"
                    value={createSku}
                    onChange={(e) => setCreateSku(e.target.value)}
                    placeholder="e.g. WIDGET-001"
                    style={inputStyle}
                    required
                  />
                </div>
                <div>
                  <label htmlFor="create-product-name" style={labelStyle}>
                    Name *
                  </label>
                  <input
                    id="create-product-name"
                    type="text"
                    value={createName}
                    onChange={(e) => setCreateName(e.target.value)}
                    placeholder="Product name"
                    style={inputStyle}
                    required
                  />
                </div>
                <div>
                  <label htmlFor="create-product-category" style={labelStyle}>
                    Category *
                  </label>
                  <select
                    id="create-product-category"
                    value={createCategoryId}
                    onChange={(e) => setCreateCategoryId(e.target.value)}
                    style={inputStyle}
                    required
                  >
                    <option value="">Select category...</option>
                    {categories.map((c) => (
                      <option key={c.id} value={c.id}>
                        {c.name}
                      </option>
                    ))}
                  </select>
                </div>
                <div>
                  <label htmlFor="create-product-unit" style={labelStyle}>
                    Unit of Measure *
                  </label>
                  <select
                    id="create-product-unit"
                    value={createUnitId}
                    onChange={(e) => setCreateUnitId(e.target.value)}
                    style={inputStyle}
                    required
                  >
                    <option value="">Select unit...</option>
                    {units.map((u) => (
                      <option key={u.id} value={u.id}>
                        {u.name} ({u.abbreviation}, {u.precision} dp)
                      </option>
                    ))}
                  </select>
                </div>
              </div>
              <div style={{ marginBottom: 12 }}>
                <label htmlFor="create-product-description" style={labelStyle}>
                  Description
                </label>
                <textarea
                  id="create-product-description"
                  rows={2}
                  value={createDescription}
                  onChange={(e) => setCreateDescription(e.target.value)}
                  placeholder="Optional product description"
                  style={inputStyle}
                />
              </div>
              <div style={{ display: 'flex', gap: 8 }}>
                <button
                  type="submit"
                  className="btn btn-primary"
                  disabled={createMutation.isPending}
                >
                  {createMutation.isPending ? 'Creating...' : 'Create Product'}
                </button>
                <button
                  type="button"
                  className="btn"
                  onClick={() => {
                    resetCreateForm();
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
            alignItems: 'flex-end',
            gap: 12,
            marginBottom: 16,
            flexWrap: 'wrap'
          }}
        >
          <div style={{ display: 'flex', gap: 12, alignItems: 'flex-end', flexWrap: 'wrap' }}>
            <div style={{ minWidth: 220 }}>
              <label htmlFor="products-search" style={labelStyle}>
                Search
              </label>
              <input
                id="products-search"
                type="search"
                value={searchInput}
                onChange={(e) => setSearchInput(e.target.value)}
                placeholder="Search by SKU or name..."
                style={inputStyle}
              />
            </div>

            {canReadCategories && (
              <div style={{ minWidth: 180 }}>
                <label htmlFor="products-category-filter" style={labelStyle}>
                  Category
                </label>
                <select
                  id="products-category-filter"
                  value={categoryFilter}
                  onChange={(e) => {
                    setCategoryFilter(e.target.value);
                    setPage(1);
                  }}
                  style={inputStyle}
                >
                  <option value="">All Categories</option>
                  {categories.map((c) => (
                    <option key={c.id} value={c.id}>
                      {c.name}
                    </option>
                  ))}
                </select>
              </div>
            )}

            <div>
              <span style={{ ...labelStyle, marginBottom: 6 }}>Status</span>
              <div style={{ display: 'flex', gap: 6 }}>
                {(['active', 'inactive', 'all'] as ActiveFilter[]).map((filter) => (
                  <button
                    key={filter}
                    type="button"
                    className={`btn${activeFilter === filter ? ' btn-primary' : ''}`}
                    style={{ padding: '6px 10px', fontSize: 13 }}
                    onClick={() => {
                      setActiveFilter(filter);
                      setPage(1);
                    }}
                  >
                    {filter === 'active'
                      ? 'Active'
                      : filter === 'inactive'
                        ? 'Inactive'
                        : 'All'}
                  </button>
                ))}
              </div>
            </div>

            <div style={{ minWidth: 160 }}>
              <label htmlFor="products-sort" style={labelStyle}>
                Sort By
              </label>
              <select
                id="products-sort"
                value={`${sortField}:${sortDirection}`}
                onChange={(e) => {
                  const [nextField, nextDir] = e.target.value.split(':') as [
                    SortField,
                    SortDirection
                  ];
                  setSortField(nextField);
                  setSortDirection(nextDir);
                }}
                style={inputStyle}
              >
                <option value="sku:asc">SKU (A-Z)</option>
                <option value="sku:desc">SKU (Z-A)</option>
                <option value="name:asc">Name (A-Z)</option>
                <option value="name:desc">Name (Z-A)</option>
                <option value="status:desc">Status (Active first)</option>
                <option value="status:asc">Status (Inactive first)</option>
              </select>
            </div>
          </div>

          {data && (
            <span style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>
              {data.totalCount} product{data.totalCount === 1 ? '' : 's'}
            </span>
          )}
        </div>

        {productsQuery.isLoading ? (
          <LoadingState label="Loading products..." />
        ) : productsQuery.isError ? (
          <ErrorState
            message={getProductErrorMessage(productsQuery.error)}
            onRetry={() => void productsQuery.refetch()}
          />
        ) : !data || sortedItems.length === 0 ? (
          <div style={{ padding: '20px 0', color: 'var(--color-text-muted)' }}>
            No products found for the selected filters.
          </div>
        ) : (
          <>
            <div style={{ overflowX: 'auto' }}>
              <table style={{ width: '100%', borderCollapse: 'collapse', textAlign: 'left' }}>
                <thead>
                  <tr>
                    <th style={thStyle}>
                      <button
                        type="button"
                        onClick={() => handleSortHeaderClick('sku')}
                        style={{
                          background: 'none',
                          border: 'none',
                          padding: 0,
                          font: 'inherit',
                          fontWeight: 600,
                          color: 'inherit',
                          cursor: 'pointer'
                        }}
                      >
                        SKU{renderSortIndicator('sku')}
                      </button>
                    </th>
                    <th style={thStyle}>
                      <button
                        type="button"
                        onClick={() => handleSortHeaderClick('name')}
                        style={{
                          background: 'none',
                          border: 'none',
                          padding: 0,
                          font: 'inherit',
                          fontWeight: 600,
                          color: 'inherit',
                          cursor: 'pointer'
                        }}
                      >
                        Name{renderSortIndicator('name')}
                      </button>
                    </th>
                    <th style={thStyle}>Category</th>
                    <th style={thStyle}>Unit</th>
                    <th style={thStyle}>
                      <button
                        type="button"
                        onClick={() => handleSortHeaderClick('status')}
                        style={{
                          background: 'none',
                          border: 'none',
                          padding: 0,
                          font: 'inherit',
                          fontWeight: 600,
                          color: 'inherit',
                          cursor: 'pointer'
                        }}
                      >
                        Status{renderSortIndicator('status')}
                      </button>
                    </th>
                    <th style={thStyle}>Updated</th>
                    <th style={thStyle}>Actions</th>
                  </tr>
                </thead>
                <tbody>
                  {sortedItems.map((p) => {
                    const unit = unitById.get(p.unitOfMeasureId);
                    const categoryName = categoryNameById.get(p.categoryId);
                    return (
                      <tr key={p.id}>
                        <td style={{ ...tdStyle, fontFamily: 'var(--font-mono)' }}>
                          <Link to={`/catalog/products/${p.id}`}>{p.sku}</Link>
                        </td>
                        <td style={{ ...tdStyle, fontWeight: 500 }}>
                          <Link to={`/catalog/products/${p.id}`}>{p.name}</Link>
                        </td>
                        <td style={{ ...tdStyle, color: 'var(--color-text-muted)' }}>
                          {categoryName ?? '-'}
                        </td>
                        <td style={{ ...tdStyle, color: 'var(--color-text-muted)' }}>
                          {unit ? `${unit.abbreviation} (${unit.precision} dp)` : '-'}
                        </td>
                        <td style={tdStyle}>
                          <span
                            className="badge"
                            style={
                              p.isActive
                                ? {
                                    background: 'var(--color-success-soft)',
                                    color: 'var(--color-success)'
                                  }
                                : undefined
                            }
                          >
                            {p.isActive ? 'Active' : 'Inactive'}
                          </span>
                        </td>
                        <td style={{ ...tdStyle, color: 'var(--color-text-muted)' }}>
                          {formatDateTime(p.updatedAtUtc ?? p.createdAtUtc)}
                        </td>
                        <td style={tdStyle}>
                          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                            <Link to={`/catalog/products/${p.id}`}>Details</Link>
                            {canReadInventoryStock && (
                              <Link to={`/inventory/products/${p.id}`}>Stock</Link>
                            )}
                            <PermissionGate permission="catalog.products.update">
                              <button
                                type="button"
                                className="btn"
                                style={{ padding: '4px 8px', fontSize: 12 }}
                                onClick={() => openEditModal(p)}
                              >
                                Edit
                              </button>
                            </PermissionGate>
                            {p.isActive && (
                              <PermissionGate permission="catalog.products.delete">
                                <button
                                  type="button"
                                  className="btn"
                                  style={{ padding: '4px 8px', fontSize: 12 }}
                                  disabled={deactivateMutation.isPending}
                                  onClick={() => void handleDeactivate(p)}
                                >
                                  Deactivate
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

      <PermissionGate permission="catalog.products.update">
        {editingProduct && (
          <div
            role="dialog"
            aria-modal="true"
            aria-labelledby="edit-product-title"
            style={{
              position: 'fixed',
              inset: 0,
              background: 'rgba(0, 0, 0, 0.4)',
              display: 'flex',
              alignItems: 'center',
              justifyContent: 'center',
              padding: 16,
              zIndex: 50
            }}
          >
            <div className="card" style={{ width: '100%', maxWidth: 540 }}>
              <h2 id="edit-product-title" style={{ margin: '0 0 12px', fontSize: 16 }}>
                Edit Product: {editingProduct.sku}
              </h2>
              {editError && (
                <div className="alert-error" role="alert" style={{ marginBottom: 12 }}>
                  {editError}
                </div>
              )}
              <form onSubmit={handleEditSubmit} noValidate>
                <div
                  style={{
                    display: 'grid',
                    gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))',
                    gap: 12,
                    marginBottom: 12
                  }}
                >
                  <div>
                    <label htmlFor="edit-product-sku" style={labelStyle}>
                      SKU *
                    </label>
                    <input
                      id="edit-product-sku"
                      type="text"
                      value={editSku}
                      onChange={(e) => setEditSku(e.target.value)}
                      style={inputStyle}
                      required
                    />
                  </div>
                  <div>
                    <label htmlFor="edit-product-name" style={labelStyle}>
                      Name *
                    </label>
                    <input
                      id="edit-product-name"
                      type="text"
                      value={editName}
                      onChange={(e) => setEditName(e.target.value)}
                      style={inputStyle}
                      required
                    />
                  </div>
                  <div>
                    <label htmlFor="edit-product-category" style={labelStyle}>
                      Category *
                    </label>
                    <select
                      id="edit-product-category"
                      value={editCategoryId}
                      onChange={(e) => setEditCategoryId(e.target.value)}
                      style={inputStyle}
                      required
                    >
                      <option value="">Select category...</option>
                      {categories.map((c) => (
                        <option key={c.id} value={c.id}>
                          {c.name}
                        </option>
                      ))}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="edit-product-unit" style={labelStyle}>
                      Unit of Measure *
                    </label>
                    <select
                      id="edit-product-unit"
                      value={editUnitId}
                      onChange={(e) => setEditUnitId(e.target.value)}
                      style={inputStyle}
                      required
                    >
                      <option value="">Select unit...</option>
                      {units.map((u) => (
                        <option key={u.id} value={u.id}>
                          {u.name} ({u.abbreviation}, {u.precision} dp)
                        </option>
                      ))}
                    </select>
                  </div>
                </div>
                <div style={{ marginBottom: 12 }}>
                  <label htmlFor="edit-product-description" style={labelStyle}>
                    Description
                  </label>
                  <textarea
                    id="edit-product-description"
                    rows={2}
                    value={editDescription}
                    onChange={(e) => setEditDescription(e.target.value)}
                    style={inputStyle}
                  />
                </div>
                <div style={{ display: 'flex', gap: 8 }}>
                  <button
                    type="submit"
                    className="btn btn-primary"
                    disabled={updateMutation.isPending}
                  >
                    {updateMutation.isPending ? 'Saving...' : 'Save Changes'}
                  </button>
                  <button type="button" className="btn" onClick={closeEditModal}>
                    Cancel
                  </button>
                </div>
              </form>
            </div>
          </div>
        )}
      </PermissionGate>
    </div>
  );
}
