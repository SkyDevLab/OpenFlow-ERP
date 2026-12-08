export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export enum StockMovementType {
  OpeningBalance = 1,
  Receipt = 2,
  Issue = 3,
  AdjustmentIn = 4,
  AdjustmentOut = 5,
  TransferOut = 6,
  TransferIn = 7
}

export interface ProductDto {
  id: string;
  sku: string;
  name: string;
  description: string | null;
  categoryId: string;
  categoryName: string;
  unitOfMeasureId: string;
  unitAbbreviation: string;
  unitDecimalPrecision: number;
  isActive: boolean;
  createdAtUtc: string;
  updatedAtUtc: string | null;
}

export interface WarehouseDto {
  id: string;
  code: string;
  name: string;
  description: string | null;
  address: string | null;
  isActive: boolean;
  createdAtUtc: string;
  updatedAtUtc: string | null;
}

export interface CreateWarehouseRequest {
  code: string;
  name: string;
  description: string | null;
  address: string | null;
}

export interface UpdateWarehouseRequest {
  code: string;
  name: string;
  description: string | null;
  address: string | null;
}

export interface StorageLocationDto {
  id: string;
  warehouseId: string;
  code: string;
  name: string;
  parentLocationId: string | null;
  isActive: boolean;
  createdAtUtc: string;
  updatedAtUtc: string | null;
}

export interface CreateStorageLocationRequest {
  code: string;
  name: string;
  parentLocationId: string | null;
}

export interface UpdateStorageLocationRequest {
  code: string;
  name: string;
  parentLocationId: string | null;
}

export interface StockBalanceDto {
  id: string;
  productId: string;
  productSku: string;
  productName: string;
  warehouseId: string;
  warehouseCode: string;
  storageLocationId: string | null;
  storageLocationCode: string | null;
  quantityOnHand: number;
  version: number;
  updatedAtUtc: string | null;
}

export interface StockMovementDto {
  id: string;
  productId: string;
  warehouseId: string;
  storageLocationId: string | null;
  movementType: StockMovementType;
  quantity: number;
  referenceNumber: string | null;
  reason: string | null;
  transferGroupId: string | null;
  reversedMovementId: string | null;
  occurredAtUtc: string;
  createdAtUtc: string;
}

export interface StockChangeRequest {
  productId: string;
  warehouseId: string;
  storageLocationId: string | null;
  quantity: number;
  referenceNumber: string | null;
  reason: string | null;
  occurredAtUtc: string | null;
  unitCost?: number | null;
}

export interface StockAdjustmentRequest {
  productId: string;
  warehouseId: string;
  storageLocationId: string | null;
  quantityDelta: number;
  reason: string;
  referenceNumber: string | null;
  occurredAtUtc: string | null;
  unitCost?: number | null;
}

export interface TransferStockRequest {
  productId: string;
  sourceWarehouseId: string;
  sourceStorageLocationId: string | null;
  destinationWarehouseId: string;
  destinationStorageLocationId: string | null;
  quantity: number;
  referenceNumber: string | null;
  reason: string | null;
  occurredAtUtc: string | null;
}

export interface ReverseTransferRequest {
  reason: string;
  referenceNumber: string | null;
  occurredAtUtc: string | null;
}

export interface StockOperationResult {
  movementId: string;
  productId: string;
  warehouseId: string;
  storageLocationId: string | null;
  movementType: StockMovementType;
  quantity: number;
  balanceOnHand: number;
  occurredAtUtc: string;
  unitCost: number | null;
  totalValueChange: number | null;
  currencyCode: string | null;
}

export interface TransferOperationResult {
  transferGroupId: string;
  outboundMovementId: string;
  inboundMovementId: string;
  productId: string;
  quantity: number;
  sourceBalanceOnHand: number;
  destinationBalanceOnHand: number;
  occurredAtUtc: string;
  transferredValue: number | null;
  currencyCode: string | null;
}

// Worker 1 — Dashboard & Valued Stock Query DTOs
export interface RecentStockMovementDto {
  id: string;
  productId: string;
  productSku: string;
  productName: string;
  warehouseId: string;
  warehouseCode: string;
  storageLocationId: string | null;
  storageLocationCode: string | null;
  movementType: StockMovementType;
  quantity: number;
  unitCost: number | null;
  totalValueChange: number | null;
  currencyCode: string | null;
  referenceNumber: string | null;
  occurredAtUtc: string;
}

export interface InventoryDashboardDto {
  totalQuantityOnHand: number;
  totalInventoryValue: number;
  currencyCode: string | null;
  activeWarehouseCount: number;
  totalWarehouseCount: number;
  stockedProductCount: number;
  zeroStockAccountCount: number;
  recentMovements: RecentStockMovementDto[];
}

export interface ValuedStockItemDto {
  balanceId: string;
  productId: string;
  productSku: string;
  productName: string;
  warehouseId: string;
  warehouseCode: string;
  storageLocationId: string | null;
  storageLocationCode: string | null;
  quantityOnHand: number;
  movingAverageUnitCost: number;
  totalValue: number;
  currencyCode: string | null;
  updatedAtUtc: string | null;
}

// Worker 5 — Product Valuation Detail & Ledger DTOs
export interface ProductLocationValuationDto {
  balanceId: string;
  warehouseId: string;
  warehouseCode: string;
  warehouseName: string;
  storageLocationId: string | null;
  storageLocationCode: string | null;
  storageLocationName: string | null;
  quantityOnHand: number;
  movingAverageUnitCost: number;
  totalValue: number;
  currencyCode: string | null;
  updatedAtUtc: string | null;
}

export interface ProductValuationDetailDto {
  productId: string;
  productSku: string;
  productName: string;
  unitAbbreviation: string;
  unitDecimalPrecision: number;
  totalQuantityOnHand: number;
  totalInventoryValue: number;
  weightedAverageUnitCost: number;
  currencyCode: string | null;
  locations: ProductLocationValuationDto[];
}

export interface InventoryValuationEntryDto {
  id: string;
  valuationAccountId: string;
  productId: string;
  warehouseId: string;
  warehouseCode: string;
  storageLocationId: string | null;
  storageLocationCode: string | null;
  sourceStockMovementId: string;
  sourceOperationType: StockMovementType;
  quantityChange: number;
  unitCost: number;
  totalValueChange: number;
  currencyCode: string;
  resultingQuantity: number;
  resultingInventoryValue: number;
  resultingMovingAverageUnitCost: number;
  effectiveDate: string;
  createdAtUtc: string;
  reversedValuationEntryId: string | null;
}

// Batch 2 Worker 3 — Detailed Movements & Reconciliation DTOs
export interface DetailedStockMovementDto {
  id: string;
  productId: string;
  productSku: string;
  productName: string;
  warehouseId: string;
  warehouseCode: string;
  storageLocationId: string | null;
  storageLocationCode: string | null;
  movementType: StockMovementType;
  quantity: number;
  unitCost: number | null;
  totalValueChange: number | null;
  currencyCode: string | null;
  referenceNumber: string | null;
  reason: string | null;
  transferGroupId: string | null;
  reversedMovementId: string | null;
  occurredAtUtc: string;
  createdAtUtc: string;
}

export interface DetailedStockReconciliationItemDto {
  productId: string;
  productSku: string;
  productName: string;
  warehouseId: string;
  warehouseCode: string;
  storageLocationId: string | null;
  storageLocationCode: string | null;
  persistedBalance: number;
  ledgerBalance: number;
  isConsistent: boolean;
  valuationQuantity: number;
  valuationTotalValue: number;
  currencyCode: string | null;
}
