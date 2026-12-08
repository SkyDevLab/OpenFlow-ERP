# Database Design — OpenFlow ERP

## 1. Module-Owned `DbContext` & PostgreSQL Schema Ownership

Every module owns an `internal abstract class <Module>DbContext : ModuleDbContext` and provider-specific sealed contexts (`Postgres<Module>DbContext` for production; inherited `Identity` and `Inventory` modules also retain `Sqlite<Module>DbContext`, while new modules use PostgreSQL-first persistence).

| Module | `DbContext` | PostgreSQL Schema | Migration History Table |
|---|---|---|---|
| Identity | `IdentityDbContext` | `identity` | `identity.__EFMigrationsHistory` |
| Organization | `OrganizationDbContext` | `organization` | `organization.__EFMigrationsHistory` |
| Catalog | `CatalogDbContext` | `catalog` | `catalog.__EFMigrationsHistory` |
| Inventory | `InventoryDbContext` | `inventory` | `inventory.__EFMigrationsHistory` |
| Purchasing | `PurchasingDbContext` | `purchasing` | `purchasing.__EFMigrationsHistory` |
| Sales | `SalesDbContext` | `sales` | `sales.__EFMigrationsHistory` |
| Accounting | `AccountingDbContext` | `accounting` | `accounting.__EFMigrationsHistory` |
| System | `SystemDbContext` | `system` | `system.__EFMigrationsHistory` |

`ModuleDbContext.EnsureModuleOwnership` (inherited from `OpenERPBuilderKit`) validates at EF Core model-build time that no `DbContext` maps an entity belonging to another module's assembly.

## 2. Cross-Module Data References: Foreign Keys vs. Module Contracts

| Relationship Type | Mechanism | Rationale |
|---|---|---|
| **Intra-Module** (e.g., `JournalLine.JournalEntryId -> JournalEntry.Id`, `StockBalance.WarehouseId -> Warehouse.Id`) | **PostgreSQL Foreign Key** (`OnDelete(DeleteBehavior.Restrict)`) | Strong referential integrity inside the module's own schema; cascades are avoided on financial/inventory ledgers. |
| **Cross-Module** (e.g., `StockBalance.ProductId -> Catalog.Product.Id`, `CustomerInvoice.JournalEntryId -> Accounting.JournalEntry.Id`) | **Logical `Guid` Reference + Module `.Contracts` Validation** (no SQL FK) | Preserves independent module schemas, independent migrations, and zero cross-schema coupling. |

## 3. Key, Precision, and Date/Time Conventions

- **Primary Keys**: `Guid` (`uuid` in PostgreSQL), generated in domain constructors (`EntityBase.Id = Guid.NewGuid()`, or UUIDv7 in .NET 10 `Guid.CreateVersion7()` for B-tree index locality on high-volume ledgers like `JournalLine` and `StockMovement`).
- **Monetary Amounts**: `decimal(18, 4)` (`numeric(18,4)` in PostgreSQL) for transaction/base currency amounts, unit prices, and tax amounts; rounded to currency precision (typically 2 decimals) at posting boundaries using banker's rounding (`MidpointRounding.ToEven`) or explicit currency rounding rules.
- **Quantities & Exchange Rates**: `decimal(18, 6)` (`numeric(18,6)` in PostgreSQL), matching `OpenERPBuilderKit`'s `StockMovement` and `StockBalance`.
- **Dates & Timestamps**:
  - Instantaneous events (`CreatedAtUtc`, `UpdatedAtUtc`, `OccurredAtUtc`, `PostedAtUtc`): `DateTimeOffset` stored as `timestamptz` in PostgreSQL, always normalized to UTC via `AuditTimestampsInterceptor`.
  - Business/Accounting dates (`PostingDate`, `OrderDate`, `DueDate`, `PeriodStartDate`): `DateOnly` (`date` in PostgreSQL) so timezone offsets never shift an invoice or journal entry across fiscal period boundaries.
- **Table & Column Naming**: `snake_case` table names (matching `OpenERPBuilderKit`: `stock_balances`, `stock_movements`, `products`) configured explicitly via `IEntityTypeConfiguration<T>`.

## 4. Concurrency Strategy

1. **Optimistic Concurrency (`Version` token)**:
   - `StockBalance`, `Account` balances/summaries (if cached), `ReceivableItem`/`PayableItem` open balances, and mutable header aggregates (`PurchaseOrder`, `SalesOrder`, `FiscalPeriod`) carry a `long Version` property configured with `.IsConcurrencyToken()`, incremented on every domain mutation.
   - Services like `InventoryStockService` retry transient `DbUpdateConcurrencyException` (up to `MaxConcurrencyRetries = 8`) when applying deltas.
2. **PostgreSQL Pessimistic / Atomic Guards where needed**:
   - `NumberSequence` allocation uses `SELECT ... FOR UPDATE` (or atomic `UPDATE ... RETURNING`) inside a short transaction to guarantee gap-free or strictly monotonic document numbers under concurrency.
   - `StockBalance` and `JournalEntry` enforce database `CHECK` constraints (`QuantityOnHand >= 0`, `Quantity > 0`, `DebitBase >= 0`, `CreditBase >= 0`).

## 5. Migration Strategy

- **Independent Module Migrations**: Each module owns its migrations under `Persistence/Migrations/Postgres/` and its own `__EFMigrationsHistory` table inside its schema, managed by `ModuleDatabaseMigrator`.
- **Development**: `Database:AutoMigrateOnStartup = true` runs `ModuleDatabaseMigrator.MigrateAsync()` on host startup.
- **Production**: `Database:AutoMigrateOnStartup = false`. Migrations are applied out-of-band before/during deployment via an EF migration job/init step (`dotnet ef` bundle or dedicated migration command), and `/health/ready` reports `Unhealthy` if any module has pending migrations.

## 6. Indexing Principles

- **Unique Business Keys**: `products.sku`, `accounts.code`, `customers.code`, `suppliers.code`, `journal_entries.entry_number`, `*_idempotencies.idempotency_key`.
- **Ledger Query Indexes**:
  - `journal_lines(account_id, journal_entry_id)` and `journal_entries(posting_date, status)` for Trial Balance, GL detail, and P&L/Balance Sheet queries.
  - `stock_movements(product_id, warehouse_id, occurred_at_utc)` for stock ledger pagination.
  - `receivable_items(party_id, status, due_date)` and `payable_items(party_id, status, due_date)` for AR/AP aging.
- **Filtered Unique Indexes**: For nullable composite keys such as `StockBalance(ProductId, WarehouseId, StorageLocationId)` (already proven in `OpenERPBuilderKit`).
