# ADR-0004: Inter-Module Communication, Shared Transactions & Outbox

- **Status**: Accepted
- **Date**: 2026-12-06

## Context
Posting a Customer Invoice, Goods Receipt, or Delivery Note spans multiple modules (`Sales`/`Purchasing`, `Inventory`, `Accounting`). Partial commits (e.g., Invoice marked `Posted` without a corresponding GL `JournalEntry`) would corrupt financial integrity.

## Alternatives Considered
1. **Purely eventual consistency (Outbox only) for all postings**: Allows an invoice to be marked `Posted` even if the fiscal period is closed or GL accounts are invalid, requiring complex compensating UX.
2. **Distributed 2PC (`TransactionScope` / MSDTC)**: Unsupported or fragile across separate connections in PostgreSQL.
3. **Hybrid: Synchronous `.Contracts` + Shared-Connection PostgreSQL Transaction Coordinator + Transactional Outbox**: Critical state transitions enlist module `DbContext`s on a single `NpgsqlConnection`/`DbTransaction`; non-critical side effects use a per-module Transactional Outbox.

## Decision
Use pure `.Contracts` interfaces for synchronous cross-module calls, a scoped `IModuleTransactionCoordinator` sharing one PostgreSQL connection/transaction for atomic multi-module financial/stock postings, a Transactional Outbox (`OutboxMessage` + `OutboxDispatcher`) with PostgreSQL `FOR UPDATE SKIP LOCKED` for decoupled **at-least-once** asynchronous events, reusable `IdempotencyRecord` / `IdempotencyExecutor` for operation deduplication, and `TransientRetryPolicy` for bounded transient retries.

### Coordinator, Outbox, Idempotency & Retry Semantics
- **Coordinator Lifecycle**: `IModuleTransactionCoordinator` (`ModuleTransactionCoordinator`) is scoped per request, owns one `NpgsqlConnection`, enlists `ModuleDbContext`s resolved before or after `BeginTransactionAsync`, rolls back with `CancellationToken.None` on exceptions/cancellation, and disposes both synchronously (`IDisposable`) and asynchronously (`IAsyncDisposable`). Participating contexts must not call `Database.CommitTransactionAsync()` independently.
- **Outbox Lifecycle & Delivery**: Events are written to `outbox_messages` in the same PostgreSQL transaction as business state. `OutboxDispatcher` claims batches using `FOR UPDATE SKIP LOCKED`, commits the `Processing` claim (`LockedUntilUtc`), releases DB locks before invoking `IIntegrationEventHandler<TEvent>`, and retries failures with bounded exponential backoff + jitter up to `MaxAttempts` before moving to `DeadLetter`. Abandoned `Processing` rows (`LockedUntilUtc <= now`) are reclaimed automatically. Delivery is **at-least-once**; consumers use `OutboxConsumedEvent` + `IdempotentEventConsumer` for deduplication.
- **Idempotency & Retention**: `IdempotencyExecutor` enforces unique `(OperationScope, IdempotencyKey)`, rejects mismatched `RequestFingerprint` with `IdempotencyConflictException` (`409`), reclaims abandoned `Processing` locks, and supports retention cleanup via `PurgeExpiredAsync` and `OutboxDispatcher.PurgeProcessedAsync`.
- **Retry Ownership**: `TransientRetryPolicy` retries transient DB/concurrency faults only (never validation, authorization, or idempotency conflicts), respects `CancellationToken`, and must not be stacked inside an active `IModuleTransactionCoordinator` transaction.

## Consequences
- **Positive**: Zero split-brain between subledgers and GL; immediate synchronous domain validation (closed periods, insufficient stock); reliable async side effects with dead-letter visibility.
- **Negative**: Requires `IModuleTransactionCoordinator` infrastructure in `OpenFlowErp.Infrastructure` and careful idempotency key discipline.
