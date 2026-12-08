import { useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { ApiError } from '../../../api/types';
import {
  StockAdjustmentRequest,
  StockChangeRequest,
  StockOperationResult
} from '../../../api/inventoryTypes';
import { PermissionGate } from '../../../auth/PermissionGate';
import { usePermission } from '../../../auth/usePermission';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import {
  StockOperationForm,
  StockOperationMode
} from '../components/StockOperationForm';
import {
  useActiveProducts,
  useActiveWarehouses,
  useRecordAdjustment,
  useRecordIssue,
  useRecordOpeningStock,
  useRecordReceipt
} from '../hooks/useStockOperations';
import {
  formatCurrency,
  formatMovementType,
  formatQuantity,
  formatUnitCost
} from '../inventoryFormatters';

interface OperationTabConfig {
  mode: StockOperationMode;
  label: string;
  permission: string;
  description: string;
}

const OPERATION_TABS: readonly OperationTabConfig[] = [
  {
    mode: 'opening',
    label: 'Opening Stock',
    permission: 'inventory.stock.open',
    description: 'Establish initial stock balance and unit cost for a product.'
  },
  {
    mode: 'receipt',
    label: 'Stock Receipt',
    permission: 'inventory.stock.receive',
    description: 'Receive inbound stock and recalculate Moving Average Cost.'
  },
  {
    mode: 'issue',
    label: 'Stock Issue',
    permission: 'inventory.stock.issue',
    description: 'Issue stock out of inventory using current Moving Average Cost.'
  },
  {
    mode: 'adjustment',
    label: 'Stock Adjustment',
    permission: 'inventory.stock.adjust',
    description: 'Record positive or negative inventory adjustments with a required reason.'
  }
];

const ALL_STOCK_PERMISSIONS = OPERATION_TABS.map((tab) => tab.permission);

function getErrorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    return error.detail || error.title;
  }
  if (error instanceof Error) {
    return error.message;
  }
  return 'An unexpected error occurred.';
}

export function StockOperationsPage() {
  const { hasPermission } = usePermission();

  const permittedTabs = useMemo(
    () => OPERATION_TABS.filter((tab) => hasPermission(tab.permission)),
    [hasPermission]
  );

  const [activeMode, setActiveMode] = useState<StockOperationMode>(
    () => permittedTabs[0]?.mode ?? 'opening'
  );
  const [lastResult, setLastResult] = useState<StockOperationResult | null>(null);

  useEffect(() => {
    if (
      permittedTabs.length > 0 &&
      !permittedTabs.some((tab) => tab.mode === activeMode)
    ) {
      setActiveMode(permittedTabs[0].mode);
    }
  }, [permittedTabs, activeMode]);

  const productsQuery = useActiveProducts();
  const warehousesQuery = useActiveWarehouses();

  const openingMutation = useRecordOpeningStock();
  const receiptMutation = useRecordReceipt();
  const issueMutation = useRecordIssue();
  const adjustmentMutation = useRecordAdjustment();

  const activeMutation =
    activeMode === 'opening'
      ? openingMutation
      : activeMode === 'receipt'
        ? receiptMutation
        : activeMode === 'issue'
          ? issueMutation
          : adjustmentMutation;

  const handleModeChange = (mode: StockOperationMode) => {
    setActiveMode(mode);
    openingMutation.reset();
    receiptMutation.reset();
    issueMutation.reset();
    adjustmentMutation.reset();
  };

  const handleSubmitChange = async (
    mode: 'opening' | 'receipt' | 'issue',
    request: StockChangeRequest
  ) => {
    setLastResult(null);
    const mutation =
      mode === 'opening'
        ? openingMutation
        : mode === 'receipt'
          ? receiptMutation
          : issueMutation;
    const result = await mutation.mutateAsync(request);
    setLastResult(result);
  };

  const handleSubmitAdjustment = async (request: StockAdjustmentRequest) => {
    setLastResult(null);
    const result = await adjustmentMutation.mutateAsync(request);
    setLastResult(result);
  };

  const activeTabConfig =
    OPERATION_TABS.find((tab) => tab.mode === activeMode) ?? OPERATION_TABS[0];

  const products = productsQuery.data?.items ?? [];
  const warehouses = warehousesQuery.data?.items ?? [];

  const resultProduct = lastResult
    ? products.find((p) => p.id === lastResult.productId)
    : undefined;

  return (
    <div>
      <PageHeader
        title="Stock Operations"
        subtitle="Post opening balances, receipts, issues, and inventory adjustments."
        actions={
          <Link to="/inventory/stock" className="btn">
            View Stock Balances
          </Link>
        }
      />

      <PermissionGate
        anyOf={ALL_STOCK_PERMISSIONS}
        fallback={
          <div className="card">
            <div style={{ fontWeight: 600, marginBottom: 4 }}>
              No Stock Operation Permissions
            </div>
            <p style={{ margin: 0, color: 'var(--color-text-muted)' }}>
              You do not have permission to record stock operations. Contact your
              administrator if you require access.
            </p>
          </div>
        }
      >
        {(productsQuery.isLoading || warehousesQuery.isLoading) && (
          <LoadingState label="Loading products and warehouses..." />
        )}

        {(productsQuery.isError || warehousesQuery.isError) && (
          <ErrorState
            title="Unable to load reference data"
            message={getErrorMessage(productsQuery.error ?? warehousesQuery.error)}
            onRetry={() => {
              if (productsQuery.isError) void productsQuery.refetch();
              if (warehousesQuery.isError) void warehousesQuery.refetch();
            }}
          />
        )}

        {!productsQuery.isLoading &&
          !warehousesQuery.isLoading &&
          !productsQuery.isError &&
          !warehousesQuery.isError && (
            <>
              {lastResult && (
                <div
                  role="status"
                  aria-live="polite"
                  style={{
                    background: 'var(--color-success-soft)',
                    border: '1px solid #bbf7d0',
                    color: 'var(--color-text)',
                    borderRadius: 'var(--radius-md)',
                    padding: 16,
                    marginBottom: 20
                  }}
                >
                  <div
                    style={{
                      display: 'flex',
                      justifyContent: 'space-between',
                      alignItems: 'center',
                      gap: 12,
                      flexWrap: 'wrap',
                      marginBottom: 10
                    }}
                  >
                    <div style={{ fontWeight: 700, color: 'var(--color-success)' }}>
                      Operation Posted — {formatMovementType(lastResult.movementType)}
                    </div>
                    <button
                      type="button"
                      className="btn"
                      onClick={() => setLastResult(null)}
                    >
                      Dismiss
                    </button>
                  </div>

                  <div
                    style={{
                      display: 'grid',
                      gridTemplateColumns: 'repeat(auto-fit, minmax(180px, 1fr))',
                      gap: 12,
                      fontSize: 13,
                      marginBottom: 12
                    }}
                  >
                    <div>
                      <div style={{ color: 'var(--color-text-muted)' }}>Movement ID</div>
                      <div style={{ fontFamily: 'var(--font-mono)', fontSize: 12 }}>
                        {lastResult.movementId}
                      </div>
                    </div>
                    <div>
                      <div style={{ color: 'var(--color-text-muted)' }}>
                        Balance On Hand
                      </div>
                      <div style={{ fontWeight: 600 }}>
                        {formatQuantity(
                          lastResult.balanceOnHand,
                          resultProduct?.unitDecimalPrecision ?? 2
                        )}
                        {resultProduct ? ` ${resultProduct.unitAbbreviation}` : ''}
                      </div>
                    </div>
                    <div>
                      <div style={{ color: 'var(--color-text-muted)' }}>Unit Cost</div>
                      <div style={{ fontWeight: 600 }}>
                        {formatUnitCost(lastResult.unitCost, lastResult.currencyCode)}
                      </div>
                    </div>
                    <div>
                      <div style={{ color: 'var(--color-text-muted)' }}>
                        Total Value Change
                      </div>
                      <div style={{ fontWeight: 600 }}>
                        {formatCurrency(
                          lastResult.totalValueChange,
                          lastResult.currencyCode
                        )}
                      </div>
                    </div>
                    <div>
                      <div style={{ color: 'var(--color-text-muted)' }}>Currency</div>
                      <div style={{ fontWeight: 600 }}>
                        {lastResult.currencyCode || '-'}
                      </div>
                    </div>
                  </div>

                  <Link
                    to={`/inventory/products/${lastResult.productId}`}
                    className="btn btn-primary"
                  >
                    View Product Valuation &amp; Ledger
                  </Link>
                </div>
              )}

              <div className="card">
                <div
                  role="tablist"
                  aria-label="Stock operation types"
                  style={{
                    display: 'flex',
                    gap: 8,
                    flexWrap: 'wrap',
                    borderBottom: '1px solid var(--color-border)',
                    paddingBottom: 14,
                    marginBottom: 16
                  }}
                >
                  {OPERATION_TABS.map((tab) => (
                    <PermissionGate key={tab.mode} permission={tab.permission}>
                      <button
                        type="button"
                        role="tab"
                        aria-selected={activeMode === tab.mode}
                        className={`btn ${activeMode === tab.mode ? 'btn-primary' : ''}`}
                        onClick={() => handleModeChange(tab.mode)}
                      >
                        {tab.label}
                      </button>
                    </PermissionGate>
                  ))}
                </div>

                <PermissionGate
                  permission={activeTabConfig.permission}
                  fallback={
                    <div style={{ color: 'var(--color-text-muted)' }}>
                      You do not have permission to perform {activeTabConfig.label}.
                    </div>
                  }
                >
                  <p
                    style={{
                      margin: '0 0 16px',
                      color: 'var(--color-text-muted)',
                      fontSize: 13
                    }}
                  >
                    {activeTabConfig.description}
                  </p>

                  {products.length === 0 || warehouses.length === 0 ? (
                    <div
                      style={{
                        padding: 16,
                        borderRadius: 'var(--radius-sm)',
                        background: 'var(--color-surface-muted)',
                        color: 'var(--color-text-muted)'
                      }}
                    >
                      {products.length === 0
                        ? 'No active products found. Create an active product in the catalog before posting stock movements.'
                        : 'No active warehouses found. Create an active warehouse before posting stock movements.'}
                    </div>
                  ) : (
                    <StockOperationForm
                      mode={activeMode}
                      products={products}
                      warehouses={warehouses}
                      isSubmitting={activeMutation.isPending}
                      submitError={
                        activeMutation.isError
                          ? getErrorMessage(activeMutation.error)
                          : null
                      }
                      onSubmitChange={handleSubmitChange}
                      onSubmitAdjustment={handleSubmitAdjustment}
                    />
                  )}
                </PermissionGate>
              </div>
            </>
          )}
      </PermissionGate>
    </div>
  );
}
