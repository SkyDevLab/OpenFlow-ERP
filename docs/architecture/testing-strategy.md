# Testing Strategy — OpenFlow ERP

OpenFlow ERP requires high confidence in **module isolation**, **accounting correctness**, and **inventory concurrency**.

## 1. Test Pyramid & Suites

| Suite | Project / Tooling | Scope & Purpose |
|---|---|---|
| **Unit Tests** | `OpenFlowErp.Tests.Unit` (xUnit) | Domain entities, state machines, double-entry validation, MAC costing math, tax/FX rounding, permission definitions, `TimeProvider` deterministic time. |
| **Architecture Tests** | `OpenFlowErp.Tests.Architecture` (xUnit) | `DependencyRulesTests`, `EndpointAuthorizationTests`, `ModuleCoverageTests` — enforces `.Contracts`-only cross-module deps, `internal` DbContexts, and `Permission:*` policies on all endpoints. |
| **Integration Tests (PostgreSQL)** | `OpenFlowErp.Tests.Integration` (xUnit + `WebApplicationFactory` + PostgreSQL) | Full HTTP pipeline, EF Core migrations, idempotency tables, `IModuleTransactionCoordinator` rollback/commit, and real PostgreSQL constraints. |
| **Frontend Unit & Component Tests** | Vitest + React Testing Library | `httpClient` refresh/retry, `PermissionGate`, `ProtectedRoute`, form validation (Zod), Journal Entry balancing UI. |
| **Functional / E2E Tests** | Playwright | End-to-end browser flows: Login, Organization setup, Procure-to-Pay, Order-to-Cash, Manual Journal Entry & Reversal, Period Close. |
| **Docker Deployment Smoke Tests** | Shell / CI workflow | Builds production Docker images, runs `docker compose up -d`, applies migrations, polls `/health/live` & `/health/ready`, executes API smoke check, verifies `pg_dump`/`pg_restore`. |

## 2. Critical Domain Test Categories

### 2.1 Accounting Invariant Tests
- **Balance Invariant**: Posting any `JournalEntry` with `SUM(DebitBase) != SUM(CreditBase)` is rejected; Trial Balance across all posted entries always nets to `0.00`.
- **Immutability**: Attempting to update or delete a `Posted` `JournalEntry` or `JournalLine` fails.
- **Reversal Accuracy**: Reversing a posted entry produces exact negated lines and net zero impact across the original + reversal pair.
- **Period Lock Enforcement**: Posting into `HardClosed` (or `SoftClosed` without elevated permission) fails deterministically.
- **Subledger Reconciliation**: After mixed Sales, Purchasing, Payments, and FX settlements, `SUM(ReceivableItem.OpenAmountBase) == GL(AR Control)` and `SUM(PayableItem.OpenAmountBase) == GL(AP Control)`.

### 2.2 Inventory Concurrency Tests
- **Parallel Issue Race**: N concurrent tasks attempting to issue stock from the same `(Product, Warehouse, StorageLocation)` never drive `QuantityOnHand < 0` and never lose updates (verified against real PostgreSQL).
- **Idempotency Under Concurrency**: Duplicate concurrent requests with the same `Idempotency-Key` produce exactly one `StockMovement` and identical HTTP responses.

### 2.3 Cross-Module Workflow Tests
- **Atomic Rollback**: Injecting a failure in `Accounting` during `CustomerInvoice.Post` or `DeliveryNote.Post` rolls back `Sales` status and `Inventory` `StockMovement`s/`StockBalance`s completely.
- **End-to-End P2P & O2C**: Full workflow from PO -> Receipt -> Bill -> Vendor Payment and SO -> Delivery -> Invoice -> Customer Payment, asserting final GL balances, Inventory valuation, and AR/AP open amounts.

## 3. CI Execution Strategy

- Every PR runs: `dotnet build` (`TreatWarningsAsErrors=true`), Unit tests, Architecture tests, PostgreSQL Integration tests (against a `postgres:17` CI service container), Frontend `tsc -b` + `vitest run`.
- Main branch / release pipeline additionally runs: Playwright E2E suite and Docker Compose build + health/migration smoke test.
