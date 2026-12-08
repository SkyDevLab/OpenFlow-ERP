# Integration Patterns — OpenFlow ERP

## 1. Communication Mechanisms

Modules communicate **exclusively** through:
1. **Synchronous In-Process `.Contracts` Interfaces**: Pure C# interfaces and DTOs/records in `OpenFlowErp.Modules.<Name>.Contracts` (e.g., `IInventoryStockService`, `IAccountingPostingService`, `ICatalogLookupService`, `INumberSequenceService`).
2. **Asynchronous Domain Events via Transactional Outbox**: Pure event records in `*.Contracts.Events` persisted to the producing module's `outbox_messages` table in the same database transaction as the domain state change.

Direct `DbContext` sharing, cross-schema SQL joins, or direct references between module implementation assemblies are **forbidden** and blocked by `DependencyRulesTests`.

## 2. Shared-Connection PostgreSQL Transaction Coordinator

When a single user action spans multiple modules and requires **strict atomicity** (for example, posting a `DeliveryNote` in `Sales` must issue stock in `Inventory` AND post COGS in `Accounting`):

```mermaid
sequenceDiagram
    participant API as Sales Endpoint
    participant Tx as IModuleTransactionCoordinator
    participant Sal as SalesDbContext
    participant Inv as InventoryDbContext
    participant Acc as AccountingDbContext

    API->>Tx: BeginTransactionAsync()
    Tx->>Tx: Open single NpgsqlConnection + BeginTransaction
    API->>Sal: Mark DeliveryNote = Posted
    API->>Inv: IInventoryContract.IssueStockAsync(...)
    Inv->>Inv: Enlist InventoryDbContext on shared Tx
    API->>Acc: IAccountingPostingService.PostAsync(...)
    Acc->>Acc: Enlist AccountingDbContext on shared Tx
    API->>Tx: CommitAsync()
    Tx-->>API: All 3 schemas commit atomically (or all roll back)
```

- **How it works**: `Infrastructure` provides a scoped `IModuleTransactionCoordinator` that opens one `NpgsqlConnection` and one `DbTransaction` when a multi-module unit of work begins. Any `ModuleDbContext` resolved in that DI scope binds to the active connection/transaction (`Database.UseTransactionAsync`).
- **Why this fits a Modular Monolith**: Each module still owns its own schema, entities, and `DbContext`—zero cross-module table coupling—while PostgreSQL guarantees atomic all-or-nothing commit.

## 3. Transactional Outbox Pattern (Decoupled Side Effects)

For non-blocking or decoupled reactions (e.g., audit aggregation, notifications, cache invalidation, or future webhook/email dispatch):
1. The producing module writes an `OutboxMessage` row inside its own `SaveChangesAsync()` in the same PostgreSQL transaction as the business change.
2. `OutboxDispatcher` (`BackgroundService` in `Infrastructure`) polls registered outbox schemas, claims batches using PostgreSQL `FOR UPDATE SKIP LOCKED`, commits the `Processing` claim (`LockedUntilUtc`), and **releases all database locks before invoking `IIntegrationEventHandler<TEvent>`**.
3. Delivery is **at-least-once** (never claimed as exactly-once). Consumers use `IdempotentEventConsumer` + `OutboxConsumedEvent` (unique `(EventId, ConsumerName)`) to handle duplicate deliveries safely.
4. Failed handlers retry with bounded exponential backoff + jitter; abandoned `Processing` records (`LockedUntilUtc <= now`) are reclaimed automatically; after `MaxAttempts` (default 5), messages move to `DeadLetter`. Processed messages are eligible for retention cleanup via `PurgeProcessedAsync` (default `ProcessedRetentionDays = 14`).

## 4. Idempotency & Retry Rules

- **Idempotency Keys**:
  - HTTP clients send `Idempotency-Key` headers on critical mutations (`POST /api/inventory/*`, `POST /api/accounting/journal-entries`, `POST /api/sales/invoices/*/post`).
  - Reusable `IdempotencyExecutor` + `IdempotencyRecord` (and `Inventory`'s `StockOperationIdempotency`) enforce unique `(OperationScope, IdempotencyKey)`, store canonical `RequestFingerprint` (SHA-256), replay identical completed requests, reject mismatched payloads with `IdempotencyConflictException` (`409`), reclaim abandoned `Processing` locks, and support retention cleanup (`PurgeExpiredAsync`).
- **Retry Policy & Ownership**:
  - `TransientRetryPolicy` retries transient PostgreSQL/concurrency faults with bounded attempts, exponential backoff + jitter, and `CancellationToken` respect—never retrying validation, domain, authorization, or idempotency-conflict errors.
  - **Single Retry Owner**: Inner services (`InventoryStockService`, `CatalogService`) must not start/retry transactions when `IModuleTransactionCoordinator.HasActiveTransaction` is true; the outer coordinator owner owns retry.
