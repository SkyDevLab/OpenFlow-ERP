import React, { useEffect, useMemo, useState } from 'react';
import {
  ProductDto,
  StockAdjustmentRequest,
  StockChangeRequest,
  WarehouseDto
} from '../../../api/inventoryTypes';
import { useWarehouseLocations } from '../hooks/useStockOperations';
import {
  formatCurrency,
  formatQuantity,
  formatUnitCost
} from '../inventoryFormatters';

export type StockOperationMode = 'opening' | 'receipt' | 'issue' | 'adjustment';
export type AdjustmentDirection = 'positive' | 'negative';

export interface StockOperationFormProps {
  mode: StockOperationMode;
  products: ProductDto[];
  warehouses: WarehouseDto[];
  isSubmitting: boolean;
  submitError: string | null;
  onSubmitChange: (
    mode: 'opening' | 'receipt' | 'issue',
    request: StockChangeRequest
  ) => Promise<void>;
  onSubmitAdjustment: (request: StockAdjustmentRequest) => Promise<void>;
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
  fontWeight: 600,
  marginBottom: 6,
  fontSize: 13
};

const fieldErrorStyle: React.CSSProperties = {
  color: 'var(--color-danger)',
  fontSize: 12,
  marginTop: 4
};

function hasExcessPrecision(value: number, precision: number): boolean {
  const safePrecision = Math.max(0, Math.min(6, precision));
  const factor = Math.pow(10, safePrecision);
  return Math.abs(value * factor - Math.round(value * factor)) > 1e-9;
}

export function StockOperationForm({
  mode,
  products,
  warehouses,
  isSubmitting,
  submitError,
  onSubmitChange,
  onSubmitAdjustment
}: StockOperationFormProps) {
  const [productFilter, setProductFilter] = useState('');
  const [productId, setProductId] = useState('');
  const [warehouseId, setWarehouseId] = useState('');
  const [storageLocationId, setStorageLocationId] = useState('');
  const [adjustmentDirection, setAdjustmentDirection] =
    useState<AdjustmentDirection>('positive');
  const [quantity, setQuantity] = useState('');
  const [unitCost, setUnitCost] = useState('');
  const [reason, setReason] = useState('');
  const [referenceNumber, setReferenceNumber] = useState('');
  const [occurredAtLocal, setOccurredAtLocal] = useState('');
  const [validationErrors, setValidationErrors] = useState<Record<string, string>>({});

  const {
    data: locationsPage,
    isLoading: locationsLoading,
    isError: locationsError
  } = useWarehouseLocations(warehouseId || null);

  const locations = locationsPage?.items ?? [];

  const filteredProducts = useMemo(() => {
    const query = productFilter.trim().toLowerCase();
    if (!query) {
      return products;
    }
    return products.filter(
      (p) =>
        p.sku.toLowerCase().includes(query) ||
        p.name.toLowerCase().includes(query) ||
        p.id === productId
    );
  }, [products, productFilter, productId]);

  const selectedProduct = useMemo(
    () => products.find((p) => p.id === productId) ?? null,
    [products, productId]
  );

  const isInbound =
    mode === 'opening' ||
    mode === 'receipt' ||
    (mode === 'adjustment' && adjustmentDirection === 'positive');

  useEffect(() => {
    setValidationErrors({});
    if (!isInbound) {
      setUnitCost('');
    }
  }, [mode, adjustmentDirection, isInbound]);

  const handleWarehouseChange = (nextWarehouseId: string) => {
    setWarehouseId(nextWarehouseId);
    setStorageLocationId('');
    setValidationErrors((prev) => {
      const next = { ...prev };
      delete next.warehouseId;
      return next;
    });
  };

  const parsedQuantity = Number(quantity);
  const isQuantityValidNumber =
    quantity.trim() !== '' && Number.isFinite(parsedQuantity) && parsedQuantity > 0;

  const parsedUnitCost = Number(unitCost);
  const isUnitCostValidNumber =
    unitCost.trim() !== '' && Number.isFinite(parsedUnitCost) && parsedUnitCost >= 0;

  const estimatedTotalValue =
    isInbound && isQuantityValidNumber && isUnitCostValidNumber
      ? parsedQuantity * parsedUnitCost
      : null;

  const validate = (): boolean => {
    const errors: Record<string, string> = {};

    if (!productId) {
      errors.productId = 'Please select a product.';
    }

    if (!warehouseId) {
      errors.warehouseId = 'Please select a warehouse.';
    }

    if (!quantity.trim()) {
      errors.quantity = 'Quantity is required.';
    } else if (!Number.isFinite(parsedQuantity) || parsedQuantity <= 0) {
      errors.quantity = 'Quantity must be greater than 0.';
    } else if (selectedProduct && hasExcessPrecision(parsedQuantity, selectedProduct.unitDecimalPrecision)) {
      errors.quantity =
        selectedProduct.unitDecimalPrecision === 0
          ? `Quantity must be a whole number for ${selectedProduct.unitAbbreviation}.`
          : `Quantity cannot exceed ${selectedProduct.unitDecimalPrecision} decimal place(s) for ${selectedProduct.unitAbbreviation}.`;
    }

    if (isInbound) {
      if (!unitCost.trim()) {
        errors.unitCost = 'Unit cost is required for inbound operations.';
      } else if (!Number.isFinite(parsedUnitCost) || parsedUnitCost < 0) {
        errors.unitCost = 'Unit cost must be 0 or greater.';
      }
    }

    if (mode === 'adjustment' && !reason.trim()) {
      errors.reason = 'Reason is required for stock adjustments.';
    }

    if (occurredAtLocal) {
      const parsedDate = new Date(occurredAtLocal);
      if (Number.isNaN(parsedDate.getTime())) {
        errors.occurredAtLocal = 'Please enter a valid date and time.';
      }
    }

    setValidationErrors(errors);
    return Object.keys(errors).length === 0;
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!validate()) {
      return;
    }

    const occurredAtUtc = occurredAtLocal
      ? new Date(occurredAtLocal).toISOString()
      : null;
    const trimmedRef = referenceNumber.trim() || null;
    const trimmedReason = reason.trim();

    if (mode === 'adjustment') {
      const quantityDelta =
        adjustmentDirection === 'positive' ? parsedQuantity : -parsedQuantity;
      const payload: StockAdjustmentRequest = {
        productId,
        warehouseId,
        storageLocationId: storageLocationId || null,
        quantityDelta,
        reason: trimmedReason,
        referenceNumber: trimmedRef,
        occurredAtUtc,
        unitCost: adjustmentDirection === 'positive' ? parsedUnitCost : null
      };
      await onSubmitAdjustment(payload);
    } else {
      const payload: StockChangeRequest = {
        productId,
        warehouseId,
        storageLocationId: storageLocationId || null,
        quantity: parsedQuantity,
        referenceNumber: trimmedRef,
        reason: trimmedReason || null,
        occurredAtUtc,
        ...(isInbound ? { unitCost: parsedUnitCost } : {})
      };
      await onSubmitChange(mode, payload);
    }

    setQuantity('');
    setUnitCost('');
    setReason('');
    setReferenceNumber('');
    setOccurredAtLocal('');
  };

  const submitLabel =
    mode === 'opening'
      ? 'Record Opening Stock'
      : mode === 'receipt'
        ? 'Record Stock Receipt'
        : mode === 'issue'
          ? 'Record Stock Issue'
          : 'Record Stock Adjustment';

  return (
    <form onSubmit={(e) => void handleSubmit(e)} noValidate>
      {submitError && (
        <div className="alert-error" role="alert" style={{ marginBottom: 16 }}>
          <div style={{ fontWeight: 600, marginBottom: 2 }}>Operation failed</div>
          <div>{submitError}</div>
        </div>
      )}

      {mode === 'adjustment' && (
        <div style={{ marginBottom: 16 }}>
          <span style={labelStyle}>Adjustment Direction *</span>
          <div style={{ display: 'flex', gap: 10, flexWrap: 'wrap' }}>
            <button
              type="button"
              className={`btn ${adjustmentDirection === 'positive' ? 'btn-primary' : ''}`}
              onClick={() => setAdjustmentDirection('positive')}
            >
              Positive (+) Inbound
            </button>
            <button
              type="button"
              className={`btn ${adjustmentDirection === 'negative' ? 'btn-primary' : ''}`}
              onClick={() => setAdjustmentDirection('negative')}
            >
              Negative (-) Outbound
            </button>
          </div>
        </div>
      )}

      <div
        style={{
          display: 'grid',
          gridTemplateColumns: 'repeat(auto-fit, minmax(260px, 1fr))',
          gap: 16,
          marginBottom: 16
        }}
      >
        <div>
          <label htmlFor="stock-op-product" style={labelStyle}>
            Product *
          </label>
          <input
            type="search"
            placeholder="Filter products by SKU or name..."
            value={productFilter}
            onChange={(e) => setProductFilter(e.target.value)}
            style={{ ...inputStyle, marginBottom: 6 }}
            aria-label="Filter products"
          />
          <select
            id="stock-op-product"
            value={productId}
            onChange={(e) => {
              setProductId(e.target.value);
              setValidationErrors((prev) => {
                const next = { ...prev };
                delete next.productId;
                return next;
              });
            }}
            style={inputStyle}
            disabled={isSubmitting}
          >
            <option value="">Select a product...</option>
            {filteredProducts.map((product) => (
              <option key={product.id} value={product.id}>
                {product.sku} — {product.name} ({product.unitAbbreviation})
              </option>
            ))}
          </select>
          {validationErrors.productId && (
            <div style={fieldErrorStyle}>{validationErrors.productId}</div>
          )}
        </div>

        <div>
          <label htmlFor="stock-op-warehouse" style={labelStyle}>
            Warehouse *
          </label>
          <select
            id="stock-op-warehouse"
            value={warehouseId}
            onChange={(e) => handleWarehouseChange(e.target.value)}
            style={inputStyle}
            disabled={isSubmitting}
          >
            <option value="">Select a warehouse...</option>
            {warehouses.map((warehouse) => (
              <option key={warehouse.id} value={warehouse.id}>
                {warehouse.code} — {warehouse.name}
              </option>
            ))}
          </select>
          {validationErrors.warehouseId && (
            <div style={fieldErrorStyle}>{validationErrors.warehouseId}</div>
          )}
        </div>

        <div>
          <label htmlFor="stock-op-location" style={labelStyle}>
            Storage Location (Optional)
          </label>
          <select
            id="stock-op-location"
            value={storageLocationId}
            onChange={(e) => setStorageLocationId(e.target.value)}
            style={inputStyle}
            disabled={!warehouseId || locationsLoading || isSubmitting}
          >
            <option value="">
              {!warehouseId
                ? 'Select a warehouse first...'
                : locationsLoading
                  ? 'Loading locations...'
                  : 'Warehouse-level (no specific location)'}
            </option>
            {locations.map((loc) => (
              <option key={loc.id} value={loc.id}>
                {loc.code} — {loc.name}
              </option>
            ))}
          </select>
          {locationsError && (
            <div style={fieldErrorStyle}>
              Unable to load storage locations for this warehouse.
            </div>
          )}
        </div>

        <div>
          <label htmlFor="stock-op-quantity" style={labelStyle}>
            Quantity *{' '}
            {selectedProduct ? `(${selectedProduct.unitAbbreviation})` : ''}
          </label>
          <input
            id="stock-op-quantity"
            type="number"
            min="0"
            step="any"
            placeholder="0.00"
            value={quantity}
            onChange={(e) => {
              setQuantity(e.target.value);
              setValidationErrors((prev) => {
                const next = { ...prev };
                delete next.quantity;
                return next;
              });
            }}
            style={inputStyle}
            disabled={isSubmitting}
          />
          {selectedProduct && (
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)', marginTop: 4 }}>
              Precision: up to {selectedProduct.unitDecimalPrecision} decimal place(s)
            </div>
          )}
          {validationErrors.quantity && (
            <div style={fieldErrorStyle}>{validationErrors.quantity}</div>
          )}
        </div>

        {isInbound && (
          <div>
            <label htmlFor="stock-op-unit-cost" style={labelStyle}>
              Unit Cost *
            </label>
            <input
              id="stock-op-unit-cost"
              type="number"
              min="0"
              step="any"
              placeholder="0.00"
              value={unitCost}
              onChange={(e) => {
                setUnitCost(e.target.value);
                setValidationErrors((prev) => {
                  const next = { ...prev };
                  delete next.unitCost;
                  return next;
                });
              }}
              style={inputStyle}
              disabled={isSubmitting}
            />
            {validationErrors.unitCost && (
              <div style={fieldErrorStyle}>{validationErrors.unitCost}</div>
            )}
          </div>
        )}

        <div>
          <label htmlFor="stock-op-reference" style={labelStyle}>
            Reference Number (Optional)
          </label>
          <input
            id="stock-op-reference"
            type="text"
            placeholder="e.g. PO-2026-001, GRN-104"
            value={referenceNumber}
            onChange={(e) => setReferenceNumber(e.target.value)}
            style={inputStyle}
            disabled={isSubmitting}
          />
        </div>

        <div>
          <label htmlFor="stock-op-occurred-at" style={labelStyle}>
            Occurred At (Optional)
          </label>
          <input
            id="stock-op-occurred-at"
            type="datetime-local"
            value={occurredAtLocal}
            onChange={(e) => setOccurredAtLocal(e.target.value)}
            style={inputStyle}
            disabled={isSubmitting}
          />
          {validationErrors.occurredAtLocal && (
            <div style={fieldErrorStyle}>{validationErrors.occurredAtLocal}</div>
          )}
        </div>
      </div>

      <div style={{ marginBottom: 16 }}>
        <label htmlFor="stock-op-reason" style={labelStyle}>
          Reason {mode === 'adjustment' ? '*' : '(Optional)'}
        </label>
        <input
          id="stock-op-reason"
          type="text"
          placeholder={
            mode === 'adjustment'
              ? 'Required: explain the stock adjustment (e.g. Cycle count variance)'
              : 'Optional notes or reason'
          }
          value={reason}
          onChange={(e) => {
            setReason(e.target.value);
            setValidationErrors((prev) => {
              const next = { ...prev };
              delete next.reason;
              return next;
            });
          }}
          style={inputStyle}
          disabled={isSubmitting}
        />
        {validationErrors.reason && (
          <div style={fieldErrorStyle}>{validationErrors.reason}</div>
        )}
      </div>

      {/* Live Cost Preview */}
      <div
        style={{
          padding: 14,
          borderRadius: 'var(--radius-md)',
          border: '1px solid var(--color-border)',
          background: 'var(--color-surface-muted)',
          marginBottom: 16
        }}
      >
        <div style={{ fontWeight: 600, fontSize: 13, marginBottom: 6 }}>
          Cost Preview
        </div>
        {isInbound ? (
          estimatedTotalValue !== null ? (
            <div style={{ display: 'flex', gap: 24, flexWrap: 'wrap', fontSize: 13 }}>
              <div>
                <span style={{ color: 'var(--color-text-muted)' }}>Quantity: </span>
                <strong>
                  {formatQuantity(
                    parsedQuantity,
                    selectedProduct?.unitDecimalPrecision ?? 2
                  )}
                  {selectedProduct ? ` ${selectedProduct.unitAbbreviation}` : ''}
                </strong>
              </div>
              <div>
                <span style={{ color: 'var(--color-text-muted)' }}>Unit Cost: </span>
                <strong>{formatUnitCost(parsedUnitCost)}</strong>
              </div>
              <div>
                <span style={{ color: 'var(--color-text-muted)' }}>
                  Estimated Total Value Impact:{' '}
                </span>
                <strong style={{ color: 'var(--color-success)' }}>
                  +{formatCurrency(estimatedTotalValue)}
                </strong>
              </div>
            </div>
          ) : (
            <div style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>
              Enter a valid quantity and unit cost to preview the estimated total value
              impact.
            </div>
          )
        ) : (
          <div style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>
            Unit cost and total value impact will be derived automatically from the
            warehouse Moving Average Cost (MAC) when posted.
            {isQuantityValidNumber && (
              <span style={{ display: 'block', marginTop: 4, color: 'var(--color-text)' }}>
                Outbound quantity:{' '}
                <strong>
                  -
                  {formatQuantity(
                    parsedQuantity,
                    selectedProduct?.unitDecimalPrecision ?? 2
                  )}
                  {selectedProduct ? ` ${selectedProduct.unitAbbreviation}` : ''}
                </strong>
              </span>
            )}
          </div>
        )}
      </div>

      <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 10 }}>
        <button
          type="submit"
          className="btn btn-primary"
          disabled={isSubmitting || products.length === 0 || warehouses.length === 0}
        >
          {isSubmitting ? 'Posting...' : submitLabel}
        </button>
      </div>
    </form>
  );
}
