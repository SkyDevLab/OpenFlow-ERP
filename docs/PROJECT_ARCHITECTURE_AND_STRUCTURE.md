# OpenFlow ERP — Complete Project Structure & Rebuild Blueprint

This document provides the complete architectural, folder, module, database, API, frontend, deployment, and CI structure of **OpenFlow ERP**, based directly on the current codebase. It is designed so a developer can understand, navigate, or recreate the entire system from scratch.

---

## 1. Tech Stack & Core Conventions

- **Backend:** ASP.NET Core 10 (`.NET 10`), Minimal APIs, EF Core 10, `OpenERPBuilderKit` (`EntityBase`, module primitives)
- **Architecture:** **Modular Monolith** with strict module boundaries:
  - Cross-module communication happens **only** via `*.Contracts` projects (`Accounting.Contracts`, `Catalog.Contracts`, `Inventory.Contracts`, `Organization.Contracts`) and integration events/outbox.
  - Modules never reference another module's `DbContext`, domain entities, or tables directly.
  - Enforced automatically by `OpenFlowErp.Tests.Architecture`.
- **Database:**
  - **Production:** PostgreSQL 17 (`Npgsql.EntityFrameworkCore.PostgreSQL`), **one schema per module** (`identity`, `organization`, `catalog`, `inventory`, `purchasing`, `sales`, `accounting`).
  - **Local Dev / Lightweight Tests:** SQLite supported for `Catalog`, `Identity`, and `Inventory`; PostgreSQL 17 required for full financial/cross-module integration tests.
- **Frontend:** React + TypeScript + Vite (`frontend/`), React Router, Vitest + Testing Library.
- **Deployment:** Docker Compose (`postgres:17-alpine`, out-of-band `migrator`, ASP.NET Core `api`, non-root `nginx:1.27-alpine` `frontend`).
- **Package Management:** Central Package Management via `Directory.Packages.props` and shared compiler settings via `Directory.Build.props`.

---

## 2. Top-Level Repository Layout

```text
OpenFlow ERP/
├── .github/workflows/ci.yml        # GitHub Actions CI (Postgres 17 + SQLite + migrations + Frontend)
├── docs/                           # Architecture ADRs, module specs, deployment, stabilization reports
│   ├── architecture/               # System, DB, domain, security, accounting, testing docs + ADRs
│   ├── decisions/                  # Lightweight architectural decision records
│   ├── deployment/                 # docker-self-hosted.md, first-run-bootstrap.md
│   ├── modules/inventory/          # Inventory API spec, domain design, business rules, UI plan
│   └── stabilization/              # INFRASTRUCTURE_VALIDATION_REPORT.md
├── eng/
│   ├── backup/
│   │   ├── backup-postgres.sh      # Custom-format pg_dump -Fc + pg_restore --list verification + pruning
│   │   └── restore-postgres.sh     # Safe pg_restore + table & __EFMigrationsHistory verification
│   └── ci/
│       └── migrations.sh           # Discovers all *ModelSnapshot.cs, generates SQL/bundles, validates idempotency
├── frontend/                       # React + TypeScript + Vite SPA + Nginx container
├── src/                            # .NET 10 modular monolith solution projects
├── tests/                          # Unit, Architecture, and Integration (SQLite + PostgreSQL 17) test projects
├── Directory.Build.props           # Shared MSBuild properties
├── Directory.Packages.props        # Central NuGet package versions
├── Dockerfile                      # Multi-stage ASP.NET Core 10 runtime (non-root, curl healthcheck)
├── docker-compose.yml              # postgres + migrator + api + frontend orchestration
├── dotnet-tools.json               # Local tool manifest (dotnet-ef 10.0.15)
├── .env.example                    # Environment variable template (copied to .env, never committed)
└── OpenFlowErp.sln                 # Solution file
```

---

## 3. Backend Solution Structure (`src/`)

### 3.1 Shared Foundation & Host

#### `OpenFlowErp.Core`
Pure abstractions with zero EF Core/ASP.NET web dependencies:
- `Domain/EntityBase.cs` — Base entity (`Id`, audit timestamps)
- `Events/IIntegrationEvent.cs`, `Events/OutboxMessage.cs` — Integration event & transactional outbox contracts
- `Modules/IModule.cs`, `Modules/ModuleDescriptor.cs` — Module registration contract
- `Persistence/DatabaseProvider.cs`, `IdempotencyRecord.cs`, `IModuleTransactionCoordinator.cs`
- `Security/IPermissionProvider.cs`, `PermissionDefinition.cs`, `PermissionCatalogValidator.cs`

#### `OpenFlowErp.Infrastructure`
Shared technical infrastructure implemented once and consumed by modules:
- `Modules/IWebModule.cs`, `ModuleExtensions.cs` — `AddModule<T>()` and `InitializeModulesAsync()`
- `Persistence/`:
  - `ModuleDbContext.cs` — Base DbContext with schema isolation and `AuditTimestampsInterceptor`
  - `ModuleTransactionCoordinator.cs` — Shared DB transaction coordinator across modules sharing the same connection
  - `IdempotencyExecutor.cs` — Idempotency-Key persistence and replay guard
  - `ModuleDatabaseMigrator.cs` — Runs EF Core migrations across all registered module DbContexts
  - `DatabaseHealthCheck.cs` — Readiness check verifying DB connectivity and zero pending migrations
  - `UtcTicksDateTimeOffsetConverter.cs`, `TransientRetryPolicy.cs`, `ModuleDesignTimeDbContextFactory.cs`
- `Outbox/` — `OutboxDispatcher.cs`, `IdempotentEventConsumer.cs`, `OutboxModelBuilderExtensions.cs`
- `Security/` — `PermissionCatalog.cs`, `PermissionAuthorizationPolicyProvider.cs`, `PermissionAuthorizationHandler.cs`, `IPermissionChecker.cs`

#### `OpenFlowErp.Api`
Composition root and HTTP host:
- `Program.cs` — Explicit module registration, `AddKeyPerFile("/run/secrets")`, `GlobalExceptionHandler`, security hardening, `--migrate` and `--bootstrap` CLI modes, `/health/live` and `/health/ready`
- `Bootstrap/BootstrapOptions.cs`, `SystemBootstrapService.cs` — Idempotent first-run seeding (company settings, fiscal year/periods, default Chart of Accounts, 9 document number sequences, initial admin user)
- `Infrastructure/GlobalExceptionHandler.cs`, `ApiSecurityOptions.cs`
- `Health/HealthCheckResponseWriter.cs`

---

### 3.2 Business Modules & Contracts

| Module | Contracts Project | API Prefix | DB Schema | Core Domain Entities |
|---|---|---|---|---|
| **Identity** | *(none)* | `/api/v1/identity` | `identity` | `User`, `Role`, `Permission`, `RefreshToken`, `PasswordResetToken` |
| **Organization** | `OpenFlowErp.Modules.Organization.Contracts` | `/api/organization` | `organization` | `CompanyProfile`, `CompanySettings`, `FiscalYear`, `FiscalPeriod`, `NumberSequence` |
| **Catalog** | `OpenFlowErp.Modules.Catalog.Contracts` | `/api/catalog` | `catalog` | `Product`, `ProductCategory`, `UnitOfMeasure` |
| **Inventory** | `OpenFlowErp.Modules.Inventory.Contracts` | `/api/inventory` | `inventory` | `Warehouse`, `StorageLocation`, `StockBalance`, `StockMovement`, `InventoryValuationHistory` |
| **Purchasing** | *(none)* | `/api/purchasing` | `purchasing` | `Supplier`, `PurchaseOrder`, `PurchaseOrderLine`, `GoodsReceipt`, `GoodsReceiptLine`, `PurchaseBill`, `PurchaseBillLine`, `SupplierPayment`, `SupplierPaymentAllocation` |
| **Sales** | *(none)* | `/api/sales` | `sales` | `Customer`, `SalesQuotation`, `SalesOrder`, `SalesDeliveryNote`, `SalesInvoice`, `SalesInvoiceLine`, `CustomerPayment`, `CustomerPaymentAllocation` |
| **Accounting** | `OpenFlowErp.Modules.Accounting.Contracts` | `/api/accounting` | `accounting` | `Account`, `JournalEntry`, `JournalLine` |

#### Standard Internal Layout of Every Module
Every `OpenFlowErp.Modules.<Name>` project follows the same vertical-slice-friendly internal layout:
```text
OpenFlowErp.Modules.<Name>/
├── <Name>Module.cs                 # IWebModule: registers services, DbContext, permissions, endpoints
├── <Name>Permissions.cs            # IPermissionProvider permission constants
├── Domain/                         # Entities, value rules, status enums, <Name>DomainException
├── Application/                    # Services, DTOs, requests/responses, query services
├── Endpoints/                      # Minimal API route groups mapped under /api/...
└── Persistence/                    # <Name>DbContext, EntityConfigurations, DesignTimeDbContextFactory, Migrations/{Postgres,Sqlite}
```

#### Cross-Module Contracts (`*.Contracts`)
- **`Organization.Contracts`**: `IOrganizationQueryService` (company base currency/settings, fiscal period open/closed checks), `INumberSequenceService` (concurrency-safe document number allocation).
- **`Catalog.Contracts`**: `ICatalogQueryService` (product, category, and UoM decimal precision lookups).
- **`Inventory.Contracts`**: `IInventoryStockOperationService` (receipts for Purchasing GRNs, issues for Sales deliveries, adjustments, transfers, Moving Average Cost valuation).
- **`Accounting.Contracts`**: `IAccountingPostingService` (atomic balanced journal posting & reversal), `IAccountingQueryService` (control account lookups for AR/AP/Cash/Tax).

---

## 4. Test Suite Structure (`tests/`)

```text
tests/
├── OpenFlowErp.Tests.Unit/           # Fast domain, math, and model/snapshot parity tests (162 tests)
├── OpenFlowErp.Tests.Architecture/   # Modular boundary, DbContext isolation, Postgres-only rules (77 tests)
└── OpenFlowErp.Tests.Integration/    # End-to-end HTTP, SQLite, Bootstrap, and PostgreSQL 17 tests (220 tests)
    └── Postgres/                     # [PostgresFact] suites requiring live PostgreSQL 17 when
                                      # OPENERP_REQUIRE_POSTGRES_TESTS=true
```

---

## 5. Frontend Structure (`frontend/src/`)

```text
frontend/src/
├── main.tsx & vite-env.d.ts
├── styles/
│   ├── tokens.css                    # Design tokens (colors, spacing, typography)
│   └── global.css                    # Base layout & component styles
├── app/
│   ├── App.tsx                       # Root component
│   ├── AppProviders.tsx              # Auth + Router providers
│   └── router.tsx                    # All routes wrapped in ProtectedRoute + requiredPermission
├── auth/
│   ├── AuthContext.tsx               # JWT + refresh token session state
│   ├── ProtectedRoute.tsx            # Auth & permission route guard
│   ├── PermissionGate.tsx            # Inline UI permission visibility gate
│   └── useAuth.ts, usePermission.ts
├── api/
│   ├── httpClient.ts                 # Fetch wrapper targeting VITE_API_BASE_URL (/), auth headers, refresh
│   ├── types.ts, businessDocumentTypes.ts
│   └── <module>*Api.ts               # Typed API clients per module (no mock data)
├── layouts/
│   ├── AppShell.tsx                  # Sidebar + topbar shell
│   └── navigation.ts                 # Permission-filtered navigation items
├── components/
│   ├── PageHeader.tsx, Breadcrumbs.tsx, ConfirmBanner.tsx
│   ├── LoadingState.tsx, ErrorState.tsx, EmptyState.tsx
│   └── documents/                    # Shared business document UI (LineEditor, StatusBadge,
│                                     # SummaryHeader, TotalsCard, TransitionBar)
├── features/
│   ├── auth/LoginPage.tsx
│   ├── dashboard/DashboardPage.tsx
│   ├── catalog/{hooks,pages}/        # ProductsPage, ProductDetailPage, CategoriesPage, UnitsPage
│   ├── inventory/{components,hooks,pages}/ # Dashboard, Warehouses, StockOverview, Operations,
│   │                                       # Transfers, Movements, Reconciliation, ProductInventoryDetail
│   ├── purchasing/{hooks,pages}/     # Suppliers, PurchaseOrders, PurchaseBills, SupplierPayments (+ Details)
│   ├── sales/{hooks,pages}/          # Customers, Quotations, SalesOrders, SalesInvoices, CustomerPayments (+ Details)
│   ├── accounting/{hooks,pages}/     # ChartOfAccounts, JournalEntries (List/Form/Detail),
│   │                                 # GeneralLedger, TrialBalance
│   ├── organization/{hooks,pages}/   # OrganizationSettings, FiscalCalendar, NumberSequences
│   ├── identity/{hooks,pages}/       # UsersPage, RolesPage
│   └── system/{AccessDeniedPage,NotFoundPage}.tsx
└── test/                             # Vitest unit & component tests (8 test files)
```

### Frontend Route Map

| Area | Routes | Required Permission |
|---|---|---|
| **Auth / Core** | `/login`, `/`, `/forbidden` | Public (`/login`) or Authenticated |
| **Catalog** | `/catalog/products`, `/catalog/products/:productId` | `catalog.products.read` |
| | `/catalog/categories` | `catalog.categories.read` |
| | `/catalog/units` | `catalog.units.read` |
| **Inventory** | `/inventory/dashboard`, `/inventory/stock`, `/inventory/products/:productId`, `/inventory/transfers`, `/inventory/movements`, `/inventory/reconciliation` | `inventory.stock.read` |
| | `/inventory/warehouses`, `/inventory/warehouses/:warehouseId` | `inventory.warehouses.read` |
| | `/inventory/operations` | Authenticated (action-gated inside page) |
| **Purchasing** | `/purchasing/suppliers`, `/purchasing/suppliers/:id` | `purchasing.suppliers.read` |
| | `/purchasing/orders`, `/purchasing/orders/:id` | `purchasing.orders.read` |
| | `/purchasing/bills`, `/purchasing/bills/:id` | `purchasing.bills.read` |
| | `/purchasing/payments`, `/purchasing/payments/:id` | `purchasing.payments.read` |
| **Sales** | `/sales/customers`, `/sales/customers/:id` | `sales.customers.read` |
| | `/sales/quotations` | `sales.quotations.read` |
| | `/sales/orders`, `/sales/orders/:id` | `sales.orders.read` |
| | `/sales/invoices`, `/sales/invoices/:id` | `sales.invoices.read` |
| | `/sales/payments`, `/sales/payments/:id` | `sales.payments.read` |
| **Accounting** | `/accounting/accounts`, `/accounting/reports/trial-balance` | `accounting.accounts.read` |
| | `/accounting/journals`, `/accounting/journals/:id`, `/accounting/reports/general-ledger` | `accounting.journals.read` |
| | `/accounting/journals/new`, `/accounting/journals/:id/edit` | `accounting.journals.manage` |
| **Organization** | `/organization/settings` | `organization.company.read` |
| | `/organization/fiscal-calendar` | `organization.fiscal_calendar.read` |
| | `/organization/number-sequences` | `organization.sequences.read` |
| **Identity** | `/identity/users` | `identity.users.read` |
| | `/identity/roles` | `identity.roles.read` |

---

## 6. Key Financial & Operational Flows

1. **First-Run Bootstrap (`SystemBootstrapService`):** Idempotently seeds `CompanySettings` (`USD`), `FY2026` + 12 monthly `FiscalPeriod`s, default Chart of Accounts (`1010 Cash`, `1020 Bank`, `1200 AR Control`, `1500 Input Tax`, `2100 AP Control`, `2200 Output Tax`, `3100 Retained Earnings`, `4100 Sales Revenue`, `5100 Purchases & Operating Expenses`), 9 `NumberSequence`s (`JE`, `PO`, `GRN`, `PBILL`, `SPAY`, `QT`, `SO`, `SINV`, `CPAY`), and the initial admin user when `Bootstrap__Enabled=true`.
2. **Purchase-to-Pay:** `Supplier` → `PurchaseOrder` (Submit) → `GoodsReceipt` (updates `Inventory` Moving Average Cost) → `PurchaseBill` (Submit & Post → balanced AP Journal via `IAccountingPostingService`) → `SupplierPayment` (allocate & Post → Debit AP, Credit Cash/Bank).
3. **Order-to-Cash:** `Customer` → `SalesQuotation` (optional) → `SalesOrder` (Confirm) → `SalesDeliveryNote` (issues `Inventory` stock) → `SalesInvoice` (Submit & Post → balanced AR Journal via `IAccountingPostingService`) → `CustomerPayment` (allocate & Post → Debit Cash/Bank, Credit AR).
4. **Record-to-Report:** Posted journals are immutable, enforce open fiscal periods, balance debits = credits, and feed `GeneralLedger` and `TrialBalance`.

---

## 7. Build, Test, Deployment & Operations Commands

### Local Development
```powershell
# Backend format, build & tests
dotnet format OpenFlowErp.sln --verify-no-changes
dotnet build OpenFlowErp.sln -c Release
dotnet test OpenFlowErp.sln -c Release --no-build

# Frontend build & tests
cd frontend
npm ci
npm run build
npm test -- --run
```

### Self-Hosted Docker Compose Production Stack
```powershell
cp .env.example .env
# Edit .env with strong POSTGRES_PASSWORD, IDENTITY_JWT_SIGNING_KEY, and bootstrap admin settings
docker compose config --quiet
docker compose up -d --build
docker compose ps -a
```
- **Migrations:** Executed out-of-band by the `migrator` service (`--migrate`); `Database__AutoMigrateOnStartup` is `false` on `api`.
- **Database Backup & Restore:**
  ```bash
  bash eng/backup/backup-postgres.sh ./backups
  bash eng/backup/restore-postgres.sh ./backups/<dump-file>.dump --yes
  ```
- **CI Migration Validation:**
  ```bash
  dotnet tool restore
  bash eng/ci/migrations.sh generate artifacts/migrations
  bash eng/ci/migrations.sh validate artifacts/migrations
  ```
