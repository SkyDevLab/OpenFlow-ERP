# Inventory Module — Domain Design

> **Status:** Approved (Milestone 3).

## 1. Overview

The **Inventory** module (`OpenFlowErp.Modules.Inventory`) is a self-contained business module within the OpenFlowErp modular monolith. It owns all inventory master data, stock balances, idempotency records, and the immutable stock movement ledger under its own isolated persistence boundary (`inventory` schema in PostgreSQL; `inventory_` table prefix in SQLite).

## 2. Core Entities

All entities inherit `EntityBase` (`Id`, `CreatedAtUtc`, `UpdatedAtUtc`) and use `decimal` (`decimal(18,6)` in relational storage) for stock quantities.

### 2.1 `Product`
- `Id` (`Guid`)
- `Sku` (`string`, normalized uppercase/trimmed, max 64, unique)
- `Name` (`string`, max 200)
- `Description` (`string?`, max 2000)
- `CategoryId` (`Guid`, FK -> `ProductCategory`)
- `UnitOfMeasureId` (`Guid`, FK -> `UnitOfMeasure`)
- `IsActive` (`bool`)
- `CreatedAtUtc`, `UpdatedAtUtc`

### 2.2 `ProductCategory`
- `Id` (`Guid`)
- `Name` (`string`, max 150)
- `Description` (`string?`, max 1000)
- `ParentCategoryId` (`Guid?`, self-referencing FK -> `ProductCategory`)
- `IsActive` (`bool`)
- `CreatedAtUtc`, `UpdatedAtUtc`

### 2.3 `UnitOfMeasure`
- `Id` (`Guid`)
- `Name` (`string`, max 100)
- `Abbreviation` (`string`, max 20, unique)
- `Precision` (`int`, 0..6) — maximum allowed decimal places for quantities
- `IsActive` (`bool`)
- `CreatedAtUtc`, `UpdatedAtUtc`

### 2.4 `Warehouse`
- `Id` (`Guid`)
- `Code` (`string`, normalized uppercase/trimmed, max 32, unique)
- `Name` (`string`, max 150)
- `Description` (`string?`, max 1000)
- `Address` (`string?`, max 500)
- `IsActive` (`bool`)
- `CreatedAtUtc`, `UpdatedAtUtc`

### 2.5 `StorageLocation`
- `Id` (`Guid`)
- `WarehouseId` (`Guid`, FK -> `Warehouse`)
- `Code` (`string`, normalized uppercase/trimmed, max 32, unique per `WarehouseId`)
- `Name` (`string`, max 150)
- `ParentLocationId` (`Guid?`, self-referencing FK -> `StorageLocation`)
- `IsActive` (`bool`)
- `CreatedAtUtc`, `UpdatedAtUtc`

### 2.6 `StockMovement` (Immutable Ledger)
- `Id` (`Guid`)
- `ProductId` (`Guid`, FK -> `Product`)
- `WarehouseId` (`Guid`, FK -> `Warehouse`)
- `StorageLocationId` (`Guid?`, FK -> `StorageLocation`)
- `MovementType` (`OpeningBalance`, `Receipt`, `Issue`, `AdjustmentIn`, `AdjustmentOut`, `TransferOut`, `TransferIn`)
- `Quantity` (`decimal(18,6)`, strictly `> 0`)
- `ReferenceNumber` (`string?`, max 100)
- `Reason` (`string?`, max 500)
- `TransferGroupId` (`Guid?`) — links paired `TransferOut` and `TransferIn` movements (and reversal pairs)
- `ReversedMovementId` (`Guid?`) — optional link when a movement is a reversal/compensation of a prior movement
- `OccurredAtUtc` (`DateTimeOffset`)
- `CreatedAtUtc` (`DateTimeOffset`)

> **Note:** `BalanceAfter` is intentionally omitted from `StockMovement`. Current stock is served from `StockBalance`, and correctness is verified by reconciling `StockBalance.QuantityOnHand` against the signed sum of `StockMovement` rows.

### 2.7 `StockBalance` (Transactional Projection)
- `Id` (`Guid`)
- `ProductId` (`Guid`, FK -> `Product`)
- `WarehouseId` (`Guid`, FK -> `Warehouse`)
- `StorageLocationId` (`Guid?`, FK -> `StorageLocation`)
- `QuantityOnHand` (`decimal(18,6)`, `>= 0`)
- `Version` (`long`, EF Core concurrency token incremented on every update)
- `CreatedAtUtc`, `UpdatedAtUtc`

### 2.8 `StockOperationIdempotency` (Idempotency Record)
- `Id` (`Guid`)
- `IdempotencyKey` (`string`, max 128, unique)
- `OperationType` (`string`, max 50)
- `RequestHash` (`string`, SHA-256 hex of canonical request payload, max 64)
- `ResponseStatusCode` (`int`)
- `ResponsePayloadJson` (`string`)
- `CreatedAtUtc` (`DateTimeOffset`)

## 3. Stock Balance & Reconciliation Strategy

See [ADR-0008](../decisions/0008-inventory-stock-balance-and-concurrency.md).
- `StockBalance` is updated transactionally in the same database transaction as `StockMovement` insertion.
- `StockMovement` is append-only; reconciliation computes the net signed sum per `(ProductId, WarehouseId, StorageLocationId)` (`OpeningBalance`, `Receipt`, `AdjustmentIn`, `TransferIn` add; `Issue`, `AdjustmentOut`, `TransferOut` subtract) and verifies equality with `StockBalance.QuantityOnHand`.
