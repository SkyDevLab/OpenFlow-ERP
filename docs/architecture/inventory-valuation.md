# Inventory Valuation Architecture — OpenFlow ERP

## 1. Overview & Scope

This document defines the **Moving Average Cost (MAC)** perpetual inventory valuation domain model implemented in `OpenFlowErp.Modules.Inventory` (P1-05-01).

## 2. Aggregation Level & Separation from `StockBalance`

- **Decision**: Valuation state is modeled as a separate aggregate (`InventoryValuationAccount`) rather than adding financial columns directly onto `StockBalance`.
- **Rationale**:
  1. `StockBalance` tracks physical bin-level stock (`(ProductId, WarehouseId, StorageLocationId?)`) for operational availability, transfers, and non-negative quantity enforcement.
  2. `InventoryValuationAccount` tracks financial valuation (`(ProductId, WarehouseId, StorageLocationId?)`, `CurrencyCode`, `ValuationMethod`, `QuantityOnHand`, `TotalValue`, `MovingAverageUnitCost`, `Version`), allowing warehouse-level or optional location-level valuation without coupling physical stock queries to financial columns.
  3. Both aggregates live in the `inventory` PostgreSQL schema (`InventoryDbContext`) and share the same filtered unique index convention for nullable `StorageLocationId`.

## 3. Domain Model & Moving Average Cost (MAC)

- **`ValuationMethod`**: `MovingAverageCost = 1` (v1 supports MAC only; extensible without premature FIFO/LIFO complexity).
- **`InventoryValuationAccount`**:
  - `QuantityOnHand`: `decimal(18, 6)` (`>= 0`)
  - `TotalValue`: `decimal(18, 4)` (`>= 0`)
  - `MovingAverageUnitCost`: `decimal(18, 6)` (`>= 0`, strictly derived: `QuantityOnHand == 0 ? 0 : Round(TotalValue / QuantityOnHand, 6)`)
  - `CurrencyCode`: 3-letter ISO 4217 code from `Organization` (`CompanySettings.BaseCurrencyCode`), never hardcoded.
  - `Version`: `long` optimistic concurrency token.
- **`InventoryValuationEntry`** (append-only, immutable ledger):
  - Captures `ValuationAccountId`, `ProductId`, `WarehouseId`, `StorageLocationId?`, `SourceStockMovementId` (unique index), `SourceOperationType`, `QuantityChange` (`decimal(18,6)`), `UnitCost` (`decimal(18,6)`), `TotalValueChange` (`decimal(18,4)`), `CurrencyCode`, `ResultingQuantity`, `ResultingInventoryValue`, `ResultingMovingAverageUnitCost`, `EffectiveDate` (`DateOnly`), `CreatedAtUtc` (`DateTimeOffset`), and `ReversedValuationEntryId?`.

## 4. Enforced Invariants

1. **Non-Negative Valuation**: `QuantityOnHand >= 0`, `TotalValue >= 0`, `MovingAverageUnitCost >= 0` enforced in both domain methods and database `CHECK` constraints.
2. **Derived Average Cost**: `MovingAverageUnitCost` has a private setter and is recalculated only by `RecordInbound`, `RecordOutbound`, and `RecordReversal`.
3. **Zero-Quantity Zero-Value**: When `QuantityOnHand` reaches `0`, `TotalValue` and `MovingAverageUnitCost` are reset to `0m` (no stale nonzero valuation or rounding dust).
4. **Append-Only Ledger**: `InventoryValuationEntry` has private setters, and `InventoryDbContext.SaveChanges`/`SaveChangesAsync` throws `InventoryDomainException` (`Conflict`) if any `InventoryValuationEntry` is `Modified` or `Deleted`.
5. **Duplicate Movement Prevention**: `IX_inventory_valuation_entries_SourceStockMovementId` (unique) prevents two valuation entries from referencing the same `StockMovement`.
6. **Currency Consistency**: All operations validate `currencyCode` against `InventoryValuationAccount.CurrencyCode`.
7. **Precision**: Quantities and unit costs use `decimal(18,6)` with `QuantityPrecisionValidator` (Catalog UoM precision 0–6); monetary totals use `decimal(18,4)`.

## 5. Stock Operation Integration (P1-05-02)

In **P1-05-02**, `InventoryStockService` atomically updates `StockBalance`, `StockMovement`, `InventoryValuationAccount`, and `InventoryValuationEntry` within the same `InventoryDbContext` transaction (enlisting in any active `IModuleTransactionCoordinator` ambient transaction):

1. **Company Currency Resolution**:
   - Every valued stock operation resolves `CompanySettingsDto.BaseCurrencyCode` via `IOrganizationQueryService.GetCompanySettingsAsync()`.
   - If company settings are missing or `BaseCurrencyCode` is blank, the operation fails clearly with `InventoryErrorKind.Conflict` (`409 Conflict`).
   - Existing valuation accounts reject currency mismatches against the resolved company base currency.
2. **Moving Average Cost (MAC) Formulas**:
   - **Opening Stock (`StockMovementType.OpeningBalance`)**: Requires `UnitCost >= 0`. Sets/adds `ValueChange = Round(Quantity * Round(UnitCost, 6), 4)` and `MAC = Round(TotalValue / QuantityOnHand, 6)`.
   - **Stock Receipt (`StockMovementType.Receipt`)**: Requires `UnitCost >= 0`. `NewValue = OldValue + Round(ReceivedQty * Round(UnitCost, 6), 4)`, `NewMAC = Round(NewValue / NewQty, 6)`.
   - **Stock Issue (`StockMovementType.Issue`)**: Rejects caller-supplied `UnitCost` overrides. Issues at current `MovingAverageUnitCost`; when `NewQty == 0`, resets `TotalValue = 0` and `MovingAverageUnitCost = 0` (eliminating rounding dust).
   - **Stock Adjustments**:
     - **Positive (`AdjustmentIn`)**: Requires `UnitCost >= 0` and updates MAC identically to a receipt.
     - **Negative (`AdjustmentOut`)**: Rejects caller-supplied `UnitCost` and deducts at current `MovingAverageUnitCost`.
3. **Warehouse Transfers & Exact Value Preservation**:
   - Accounts are locked/loaded in canonical `(WarehouseId, StorageLocationId)` order to prevent deadlocks.
   - Source reduces at its current `MovingAverageUnitCost`, producing exact monetary deduction `transferredValue = -outboundValuation.TotalValueChange` (`decimal(18,4)`).
   - Destination receives `transferredValue` via `RecordTransferInbound` (deriving `effectiveUnitCost = Round(transferredValue / Quantity, 6)`), guaranteeing `SourceValueOut == DestValueIn` to 4 decimal places across locations and warehouses.
4. **Transfer Reversals**:
   - Looks up the original `InventoryValuationEntry` rows by `SourceStockMovementId` and prevents duplicate valuation reversals.
   - Appends compensating `InventoryValuationEntry` records referencing `ReversedValuationEntryId` via `RecordReversal`, never mutating or deleting historical entries.
   - Fails clearly (`InsufficientStock` or `Conflict`) if subsequent stock or valuation operations would cause negative quantity or negative inventory value upon reversal.
5. **Concurrency & Idempotency**:
   - `StockOperationIdempotency` captures the operation result (including `UnitCost`, `TotalValueChange`, `TransferredValue`, `CurrencyCode`) in the same transaction so replayed requests return identical results without double-posting valuation.
   - `InventoryStockService` retries PostgreSQL/SQLite optimistic concurrency (`DbUpdateConcurrencyException`) and valuation unique-constraint races (`IX_inventory_valuation_accounts_*`, `IX_inventory_valuation_entries_SourceStockMovementId`).

## 6. Known Limitations (v1)

- Only `MovingAverageCost` is implemented (no FIFO/LIFO/Standard Costing).
- Backdated receipts and negative-stock valuation are not supported.
- Accounting GL journal posting (`Inventory Asset`, `COGS`, `Inventory Adjustment`) is deferred to subsequent milestones.
