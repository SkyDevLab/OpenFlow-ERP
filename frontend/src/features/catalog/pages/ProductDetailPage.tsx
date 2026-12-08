import React, { useMemo, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { usePermission } from '../../../auth/usePermission';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import {
  formatCurrency,
  formatDateTime,
  formatQuantity,
  formatUnitCost
} from '../../inventory/inventoryFormatters';
import {
  useCatalogCategoriesQuery,
  useCatalogProductDetailQuery,
  useCatalogProductValuationQuery,
  useCatalogUnitsQuery,
  useDeactivateCatalogProductMutation,
  useUpdateCatalogProductMutation
} from '../hooks/useCatalogProducts';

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

export function ProductDetailPage() {
  const { productId } = useParams<{ productId: string }>();
  const { hasPermission } = usePermission();
  const canReadCategories = hasPermission('catalog.categories.read');
  const canReadUnits = hasPermission('catalog.units.read');
  const canReadInventoryStock = hasPermission('inventory.stock.read');

  const productQuery = useCatalogProductDetailQuery(productId);
  const categoriesQuery = useCatalogCategoriesQuery(canReadCategories);
  const unitsQuery = useCatalogUnitsQuery(canReadUnits);
  const valuationQuery = useCatalogProductValuationQuery(
    productId,
    canReadInventoryStock
  );

  const updateMutation = useUpdateCatalogProductMutation();
  const deactivateMutation = useDeactivateCatalogProductMutation();

  const [isEditing, setIsEditing] = useState(false);
  const [editSku, setEditSku] = useState('');
  const [editName, setEditName] = useState('');
  const [editDescription, setEditDescription] = useState('');
  const [editCategoryId, setEditCategoryId] = useState('');
  const [editUnitId, setEditUnitId] = useState('');
  const [actionError, setActionError] = useState<string | null>(null);

  const categories = categoriesQuery.data?.items ?? [];
  const units = unitsQuery.data?.items ?? [];

  const categoryName = useMemo(() => {
    if (!productQuery.data) {
      return '-';
    }
    const found = categories.find((c) => c.id === productQuery.data?.categoryId);
    return found ? found.name : productQuery.data.categoryId;
  }, [categories, productQuery.data]);

  const unitInfo = useMemo(() => {
    if (!productQuery.data) {
      return null;
    }
    return units.find((u) => u.id === productQuery.data?.unitOfMeasureId) ?? null;
  }, [units, productQuery.data]);

  if (!productId) {
    return (
      <ErrorState
        title="Invalid route"
        message="No product ID was provided in the route."
      />
    );
  }

  if (productQuery.isLoading) {
    return <LoadingState label="Loading product details..." />;
  }

  if (productQuery.isError) {
    return (
      <ErrorState
        title="Unable to load product"
        message={getProductErrorMessage(productQuery.error)}
        onRetry={() => void productQuery.refetch()}
      />
    );
  }

  const product = productQuery.data;
  if (!product) {
    return <ErrorState title="Not found" message="Product could not be found." />;
  }

  const startEditing = () => {
    setEditSku(product.sku);
    setEditName(product.name);
    setEditDescription(product.description ?? '');
    setEditCategoryId(product.categoryId);
    setEditUnitId(product.unitOfMeasureId);
    setActionError(null);
    setIsEditing(true);
  };

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    setActionError(null);

    if (!editSku.trim()) {
      setActionError('SKU is required.');
      return;
    }
    if (!editName.trim()) {
      setActionError('Product name is required.');
      return;
    }
    if (!editCategoryId) {
      setActionError('Category is required.');
      return;
    }
    if (!editUnitId) {
      setActionError('Unit of Measure is required.');
      return;
    }

    try {
      await updateMutation.mutateAsync({
        id: product.id,
        req: {
          sku: editSku.trim(),
          name: editName.trim(),
          description: editDescription.trim() || null,
          categoryId: editCategoryId,
          unitOfMeasureId: editUnitId
        }
      });
      setIsEditing(false);
    } catch (err) {
      setActionError(getProductErrorMessage(err));
    }
  };

  const handleDeactivate = async () => {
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

  return (
    <div>
      <PageHeader
        title={`${product.name}`}
        subtitle={`SKU: ${product.sku}`}
        actions={
          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
            <Link to="/catalog/products" className="btn">
              Back to Products
            </Link>
            <PermissionGate permission="catalog.products.update">
              <button
                type="button"
                className="btn"
                onClick={() => {
                  if (isEditing) {
                    setIsEditing(false);
                    setActionError(null);
                  } else {
                    startEditing();
                  }
                }}
              >
                {isEditing ? 'Cancel Edit' : 'Edit Product'}
              </button>
            </PermissionGate>
            {product.isActive && (
              <PermissionGate permission="catalog.products.delete">
                <button
                  type="button"
                  className="btn"
                  disabled={deactivateMutation.isPending}
                  onClick={() => void handleDeactivate()}
                >
                  {deactivateMutation.isPending ? 'Deactivating...' : 'Deactivate'}
                </button>
              </PermissionGate>
            )}
          </div>
        }
      />

      {actionError && !isEditing && (
        <div className="alert-error" role="alert" style={{ marginBottom: 16 }}>
          {actionError}
        </div>
      )}

      <div className="card" style={{ marginBottom: 20 }}>
        {isEditing ? (
          <PermissionGate permission="catalog.products.update">
            <h2 style={{ margin: '0 0 12px', fontSize: 16 }}>Edit Product</h2>
            {actionError && (
              <div className="alert-error" role="alert" style={{ marginBottom: 12 }}>
                {actionError}
              </div>
            )}
            <form onSubmit={handleSave} noValidate>
              <div
                style={{
                  display: 'grid',
                  gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))',
                  gap: 12,
                  marginBottom: 12
                }}
              >
                <div>
                  <label htmlFor="detail-edit-sku" style={labelStyle}>
                    SKU *
                  </label>
                  <input
                    id="detail-edit-sku"
                    type="text"
                    value={editSku}
                    onChange={(e) => setEditSku(e.target.value)}
                    style={inputStyle}
                    required
                  />
                </div>
                <div>
                  <label htmlFor="detail-edit-name" style={labelStyle}>
                    Name *
                  </label>
                  <input
                    id="detail-edit-name"
                    type="text"
                    value={editName}
                    onChange={(e) => setEditName(e.target.value)}
                    style={inputStyle}
                    required
                  />
                </div>
                <div>
                  <label htmlFor="detail-edit-category" style={labelStyle}>
                    Category *
                  </label>
                  <select
                    id="detail-edit-category"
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
                  <label htmlFor="detail-edit-unit" style={labelStyle}>
                    Unit of Measure *
                  </label>
                  <select
                    id="detail-edit-unit"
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
                <label htmlFor="detail-edit-description" style={labelStyle}>
                  Description
                </label>
                <textarea
                  id="detail-edit-description"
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
                <button
                  type="button"
                  className="btn"
                  onClick={() => {
                    setIsEditing(false);
                    setActionError(null);
                  }}
                >
                  Cancel
                </button>
              </div>
            </form>
          </PermissionGate>
        ) : (
          <div>
            <div
              style={{
                display: 'flex',
                justifyContent: 'space-between',
                alignItems: 'center',
                marginBottom: 16
              }}
            >
              <h2 style={{ margin: 0, fontSize: 16 }}>Product Details</h2>
              <span
                className="badge"
                style={
                  product.isActive
                    ? {
                        background: 'var(--color-success-soft)',
                        color: 'var(--color-success)'
                      }
                    : undefined
                }
              >
                {product.isActive ? 'Active' : 'Inactive'}
              </span>
            </div>

            <div
              style={{
                display: 'grid',
                gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))',
                gap: 16
              }}
            >
              <div>
                <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>SKU</div>
                <div style={{ fontFamily: 'var(--font-mono)', fontWeight: 600 }}>
                  {product.sku}
                </div>
              </div>
              <div>
                <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Name</div>
                <div style={{ fontWeight: 500 }}>{product.name}</div>
              </div>
              <div>
                <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Category</div>
                <div>{categoryName}</div>
              </div>
              <div>
                <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                  Unit of Measure
                </div>
                <div>
                  {unitInfo
                    ? `${unitInfo.name} (${unitInfo.abbreviation}) — ${unitInfo.precision} decimal places`
                    : product.unitOfMeasureId}
                </div>
              </div>
              <div>
                <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Created</div>
                <div>{formatDateTime(product.createdAtUtc)}</div>
              </div>
              <div>
                <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                  Last Updated
                </div>
                <div>{formatDateTime(product.updatedAtUtc)}</div>
              </div>
            </div>

            <div style={{ marginTop: 16 }}>
              <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Description</div>
              <div style={{ marginTop: 4 }}>{product.description || '-'}</div>
            </div>
          </div>
        )}
      </div>

      {canReadInventoryStock && (
        <div className="card">
          <div
            style={{
              display: 'flex',
              justifyContent: 'space-between',
              alignItems: 'center',
              marginBottom: 16,
              flexWrap: 'wrap',
              gap: 8
            }}
          >
            <h2 style={{ margin: 0, fontSize: 16 }}>Inventory Summary</h2>
            <Link to={`/inventory/products/${product.id}`} className="btn">
              View Full Valuation Ledger
            </Link>
          </div>

          {valuationQuery.isLoading ? (
            <LoadingState label="Loading inventory summary..." />
          ) : valuationQuery.isError ? (
            <ErrorState
              title="Unable to load inventory summary"
              message={getProductErrorMessage(valuationQuery.error)}
              onRetry={() => void valuationQuery.refetch()}
            />
          ) : !valuationQuery.data ? (
            <div style={{ color: 'var(--color-text-muted)' }}>
              No inventory valuation data available for this product.
            </div>
          ) : (
            <div
              style={{
                display: 'grid',
                gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))',
                gap: 16
              }}
            >
              <div>
                <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                  Total Quantity On Hand
                </div>
                <div style={{ fontSize: 20, fontWeight: 700, fontVariantNumeric: 'tabular-nums' }}>
                  {formatQuantity(
                    valuationQuery.data.totalQuantityOnHand,
                    valuationQuery.data.unitDecimalPrecision
                  )}{' '}
                  {valuationQuery.data.unitAbbreviation}
                </div>
              </div>
              <div>
                <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                  Weighted Moving Average Cost
                </div>
                <div style={{ fontSize: 20, fontWeight: 700, fontVariantNumeric: 'tabular-nums' }}>
                  {formatUnitCost(
                    valuationQuery.data.weightedAverageUnitCost,
                    valuationQuery.data.currencyCode
                  )}
                </div>
              </div>
              <div>
                <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                  Total Inventory Value
                </div>
                <div style={{ fontSize: 20, fontWeight: 700, fontVariantNumeric: 'tabular-nums' }}>
                  {formatCurrency(
                    valuationQuery.data.totalInventoryValue,
                    valuationQuery.data.currencyCode
                  )}
                </div>
              </div>
            </div>
          )}
        </div>
      )}
    </div>
  );
}
