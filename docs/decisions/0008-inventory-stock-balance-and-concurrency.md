# ADR-0008: Inventory Stock Balance, Idempotency, and Concurrency Strategy

- **Status:** Accepted
- **Date:** 2026-12-05

## Context

The Inventory module must serve fast stock queries, enforce a strict non-negative stock policy, guarantee atomic warehouse transfers, prevent duplicate stock mutations on client retries, and work identically on both **SQLite** and **PostgreSQL** without coupling domain logic to provider-specific features.

## Decision

1. **Dual-Structure Ledger + Transactional Balance**:
   - `StockMovement` is an **append-only, immutable** ledger (`BalanceAfter` is omitted).
   - `StockBalance` stores the current `QuantityOnHand` per `(ProductId, WarehouseId, StorageLocationId)` and is updated transactionally in the same database transaction as `StockMovement` insertion.
   - `StockBalance` can be audited and reconciled at any time against the signed sum of `StockMovement` rows.
2. **Idempotency Keys**:
   - All stock-changing operations (`OpeningBalance`, `Receipt`, `Issue`, `Adjustment`, `Transfer`, `TransferReversal`) persist a `StockOperationIdempotency` record (`IdempotencyKey`, `OperationType`, `RequestHash`, `ResponseStatusCode`, `ResponsePayloadJson`) inside the same transaction.
   - Replays with the same key and request hash return the original response; reusing a key with a different request hash fails with `409 Conflict`.
3. **Portable Optimistic Concurrency & Deadlock Avoidance**:
   - `StockBalance` uses an explicit `Version` (`long`) concurrency token (`IsConcurrencyToken()`) rather than PostgreSQL-specific `xmin`.
   - Stock mutations run inside an explicit transaction with bounded retry on `DbUpdateConcurrencyException` (and SQLite busy/lock contention).
   - Transfers lock/process source and destination balances in deterministic `(WarehouseId, StorageLocationId)` order to prevent deadlocks.
4. **Database-Level Constraints**:
   - Unique indexes on normalized `Product.Sku`, `UnitOfMeasure.Abbreviation`, `Warehouse.Code`, `(WarehouseId, StorageLocation.Code)`, `(ProductId, WarehouseId, StorageLocationId)` on `StockBalance` (including null-location uniqueness), and `StockOperationIdempotency.IdempotencyKey`.
   - `CHECK` constraints enforcing `StockMovement.Quantity > 0` and `StockBalance.QuantityOnHand >= 0`.

## Consequences

### Positive
- `O(1)` stock balance lookups with strong consistency and full auditability via the immutable movement ledger.
- Safe client retries without duplicate stock receipts, issues, adjustments, or transfers.
- Identical concurrency and constraint semantics on both SQLite and PostgreSQL.

### Negative / Risks
- High-contention updates on the exact same `(Product, Warehouse, Location)` row may trigger optimistic concurrency retries.
- SQLite's `UNIQUE` index treats `NULL` as distinct for `StorageLocationId`, requiring a partial/filtered unique index (or dedicated null-location index) in addition to the composite index so two `NULL`-location balances cannot be created for the same `(ProductId, WarehouseId)`.
