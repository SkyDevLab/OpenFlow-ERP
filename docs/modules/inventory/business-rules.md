# Inventory Module — Business Rules

> **Status:** Approved (Milestone 3).

1. **SKU Uniqueness**: Product SKUs are normalized (trimmed and uppercased) and must be unique across all products, enforced both in domain validation and by a unique database index.
2. **Product & Category Relationships**: Every product must reference an existing, active `ProductCategory`. Categories may form a hierarchy via `ParentCategoryId`, but self-parenting and cycles are forbidden.
3. **Unit of Measure (UoM) Validation & Precision**:
   - Every product must reference an existing, active `UnitOfMeasure` with `Precision` in `[0, 6]`.
   - All stock-changing quantities are validated on the server (and at the API boundary) against the product's `UnitOfMeasure.Precision`—any quantity with more decimal places than `Precision` is rejected (`400 Bad Request` / `422 Unprocessable Entity`).
4. **Warehouse & Storage Location Validation**:
   - All stock movements require an existing, active `Warehouse`.
   - If `StorageLocationId` is specified, the location must exist, be active, and belong to the specified `WarehouseId`.
5. **Opening Stock**:
   - Supported via `MovementType.OpeningBalance` for migrating existing inventory.
   - Requires a positive quantity conforming to UoM precision, active product/warehouse/location, and an idempotency key.
6. **Stock Receipt**:
   - Records incoming stock (`MovementType.Receipt`), increases `StockBalance.QuantityOnHand`, and appends an immutable `StockMovement`.
7. **Stock Issue**:
   - Records outgoing stock (`MovementType.Issue`), decreases `StockBalance.QuantityOnHand`, and appends an immutable `StockMovement`.
   - Blocked if `QuantityOnHand < quantity` (no negative stock).
8. **Stock Adjustment**:
   - Positive adjustments record `MovementType.AdjustmentIn`; negative adjustments record `MovementType.AdjustmentOut` (subject to non-negative stock policy).
   - `Reason` is required for all adjustments to preserve auditability.
9. **Stock Transfers & Reversals**:
   - Transfers between a source `(WarehouseId, StorageLocationId?)` and a distinct destination `(WarehouseId, StorageLocationId?)` execute atomically in a single transaction:
     - Appends `TransferOut` (source) and `TransferIn` (destination) sharing a `TransferGroupId`.
     - Decrements source `StockBalance` and increments destination `StockBalance`.
     - If source has insufficient stock or any validation/database step fails, the entire transaction rolls back—no partial movement or balance change is persisted.
   - Transfer reversals create a new compensating transfer pair (`TransferOut` from the original destination, `TransferIn` to the original source) with a new `TransferGroupId` and `Reason` referencing the original transfer; original movements are never modified or deleted.
10. **Negative Stock Policy**:
    - Negative `QuantityOnHand` is prohibited at both application level and database level (`CHECK (QuantityOnHand >= 0)`).
11. **Idempotency & Concurrent Stock Updates**:
    - Every stock-changing endpoint requires an idempotency key (`Idempotency-Key` header or request field).
    - Replaying the same key with the same payload returns the stored original response without re-applying the movement.
    - Reusing the same key with a different payload/operation is rejected with `409 Conflict`.
    - `StockBalance.Version` acts as an optimistic concurrency token across both SQLite and PostgreSQL; transient concurrency conflicts are retried up to a bounded limit inside a fresh transaction, and transfer balance locks/updates are ordered deterministically to avoid deadlocks.
12. **Movement Immutability & Auditability**:
    - `StockMovement` rows are append-only; no update or delete operations are exposed.
    - Every movement records `OccurredAtUtc`, `CreatedAtUtc`, `ReferenceNumber`, and `Reason`.
    - Database-level `CHECK` constraints enforce `Quantity > 0` on `StockMovement`, `QuantityOnHand >= 0` on `StockBalance`, foreign key integrity, and unique indexes.
