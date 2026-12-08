# System Architecture — OpenFlow ERP

## 1. Architectural Style

OpenFlow ERP is a **Modular Monolith** built on **ASP.NET Core 10** and **EF Core 10** with **PostgreSQL** as the production database and a **React + TypeScript** Single-Page Application (SPA) frontend, deployed via **Docker Compose**.

Why a Modular Monolith for v1:
- **ACID Transactions**: Financial postings (e.g., Customer Invoice -> AR + GL) and stock movements require strong consistency without distributed 2PC or eventual-consistency UX surprises.
- **Operational Simplicity**: Single backend deployable, single PostgreSQL instance, single Docker Compose stack—ideal for self-hosted SMBs.
- **Enforced Boundaries**: Compile-time `.Contracts` project references and Roslyn/reflection-based architecture tests prevent spaghetti coupling while keeping future extraction possible if ever needed.

## 2. Foundation Audit: `OpenERPBuilderKit`

During Phase 0, the `OpenERPBuilderKit` repository was directly inspected. Below is the verified inventory of reusable capabilities and identified gaps.

### 2.1 Verified Reusable Capabilities in `OpenERPBuilderKit`

| Area | Verified Implementation in `OpenERPBuilderKit` | Reuse Strategy in OpenFlow ERP |
|---|---|---|
| **Solution & Tooling** | `.NET 10` (`net10.0`), `TreatWarningsAsErrors=true`, `AnalysisLevel=latest`, Central Package Management (`Directory.Packages.props` with EF Core `10.0.15`, ASP.NET Core `10.0.15`, `Npgsql.EntityFrameworkCore.PostgreSQL` `10.0.4`), MIT `LICENSE`, `.template.config/template.json` (`shortName: openerp`). | Instantiate solution via `dotnet new openerp` and rename/namespace to `OpenFlowErp.*`. |
| **Core Kernel** | `IModule`, `ModuleDescriptor`, `EntityBase` (`Guid Id`, `DateTimeOffset CreatedAtUtc`, `DateTimeOffset? UpdatedAtUtc`), `DatabaseProvider` (`Sqlite`, `PostgreSQL`), `IPermissionProvider`, `PermissionDefinition`, `PermissionCatalogValidator`. Zero framework dependencies. | Reuse as-is in `OpenFlowErp.Core`. |
| **Infrastructure** | `IWebModule`, `ModuleExtensions` (`AddModule<TModule>`, `UseModuleMiddleware`, `MapModuleEndpoints`, `InitializeModulesAsync`), `ModuleDbContext` (enforces module assembly ownership, PostgreSQL schema isolation, SQLite table prefix + `UtcTicksDateTimeOffsetConverter`), `ModuleDatabaseMigrator`, `AuditTimestampsInterceptor`, `PermissionAuthorizationHandler` (fail-closed). | Reuse and extend with `IModuleTransactionCoordinator` and shared Outbox/Idempotency primitives. |
| **API Host** | `Program.cs` explicit module registration, `AddKeyPerFile` Docker secrets (`/run/secrets` / `OPENERP_SECRETS_PATH`), `GlobalExceptionHandler` + `ProblemDetails`, CORS/ForwardedHeaders/HSTS hardening, OpenAPI in dev, `/health`, `/health/ready`, `/health/live`. | Reuse as-is; add new modules explicitly in `Program.cs`. |
| **Identity Module** | `UserAccount`, `Role`, `Permission`, `UserRole`, `RolePermission`, `RefreshToken`, `PasswordResetToken`, `SecurityAuditLog`; JWT Bearer (`HS256`, `SecurityStamp`, fail-fast `JwtSigningKeyProvider`), `Pbkdf2PasswordService`, IP-based fixed-window rate limiting, `identity` schema + migrations. | Reuse as-is; add `Identity.Contracts` for user/actor lookup if needed. |
| **Inventory Module** | `Warehouse`, `StorageLocation`, `StockMovement` (append-only, `Quantity > 0` check), `StockBalance` (`QuantityOnHand >= 0` check, `long Version` concurrency token, filtered unique indexes), `StockOperationIdempotency`, `InventoryStockService` (8-retry concurrency loop). Also currently contains `Product`, `ProductCategory`, `UnitOfMeasure`. | Reuse stock balance/movement/idempotency patterns; **extract** `Product`, `ProductCategory`, `UnitOfMeasure` into the new `Catalog` module. |
| **Architecture & Integration Tests** | `DependencyRulesTests` (Core/Infra purity, `.Contracts`-only cross-module refs, `internal` DbContexts/configs, `ModuleDbContext` inheritance), `EndpointAuthorizationTests`, `ModuleCoverageTests`, `Postgres/` integration test suite. | Reuse and extend to cover all 8 modules and all `/api/*` endpoints. |
| **Frontend Foundation** | React 19, TypeScript 5.7, Vite 6, React Router 7, TanStack Query 5, Vitest 3; `src/api/httpClient`, `src/auth/` (`AuthContext`, `PermissionGate`, `ProtectedRoute`), `src/layouts/AppShell`, `src/features/`. | Reuse shell, auth, and query client; add form/validation (`react-hook-form` + `zod`), table conventions, and feature modules. |

### 2.2 Identified Gaps vs. OpenFlow ERP Requirements

1. **Missing Business Modules**: `Organization`, `Catalog` (currently embedded in `Inventory`), `Purchasing`, `Sales`, `Accounting`, and `System Management` do not exist in `OpenERPBuilderKit`.
2. **No `.Contracts` Projects**: `DependencyRulesTests` explicitly supports `*.Contracts` assemblies, but `OpenERPBuilderKit` has none yet because `Identity` and `Inventory` do not communicate.
3. **No Cross-Module Transaction / Outbox Infrastructure**: No shared PostgreSQL transaction coordinator or transactional outbox pattern exists yet.
4. **No Docker Packaging**: `OpenERPBuilderKit` contains no `Dockerfile`, `docker-compose.yml`, or Nginx SPA configuration.
5. **No Accounting / Valuation Primitives**: `Inventory` tracks quantities only (no unit cost, moving average cost, or GL account mapping).
6. **Frontend Gaps**: No standardized form validation library (`react-hook-form`/`zod`), no standardized data-table/export component, and no E2E (Playwright) test suite.
7. **License & Branding**: `OpenERPBuilderKit` MIT license is for `OpenERPBuilderKit Contributors`; OpenFlow ERP must establish its own MIT `LICENSE` and attribution.

## 3. Runtime & Deployment Architecture Overview

```mermaid
flowchart LR
    Browser["User Browser (React + TS SPA)"]
    Nginx["Frontend Container (Nginx :80/:443)"]
    Api["API Container (ASP.NET Core 10 :8080)"]
    Pg[("PostgreSQL 17+ (:5432)")]

    Browser -->|"HTTPS / HTTP"| Nginx
    Nginx -->|"Static Assets"| Browser
    Nginx -->|"/api/* Reverse Proxy"| Api
    Api -->|"Npgsql (TCP/5432)"| Pg
```

- **Single-Company Scope**: Every installation serves one legal entity/company. There is no `TenantId` column or multi-tenant row-level filtering overhead in v1.
- **Database Providers**: **PostgreSQL** is the primary and production database. SQLite support inherited from `OpenERPBuilderKit` may be retained for fast local unit/integration test runs where appropriate, but PostgreSQL is mandatory for production, CI verification, and concurrency/locking guarantees.

## 4. Cross-Cutting Concerns

- **Error Handling**: RFC 7807 `ProblemDetails` via `GlobalExceptionHandler`; domain exceptions map to deterministic 4xx status codes (`400`, `404`, `409 Conflict`, `422 Unprocessable Entity`).
- **Observability**: Structured console logging (JSON in production) with `TraceId` / `CorrelationId`, health checks (`/health/live` for process liveness, `/health/ready` for DB connectivity and pending migrations).
- **Time & Precision**: All timestamps stored and processed in UTC (`DateTimeOffset`); financial amounts use `decimal(18,4)` (or `18,6` for quantities/FX rates) with explicit rounding rules.

## 5. Resolved Phase 1 Entry Decisions

All Phase 0 open questions have been resolved:
1. **Template Consumption**: Generate OpenFlow ERP once from `OpenERPBuilderKit` via `dotnet new openerp`, then evolve independently ([ADR-0002](adr/ADR-0002-openerpbuilderkit-foundation-and-template-strategy.md)).
2. **PostgreSQL-First Persistence**: New modules (`Organization`, `Catalog`, `Purchasing`, `Sales`, `Accounting`, `System`) target PostgreSQL-first persistence without SQLite migrations; inherited `Identity` and `Inventory` retain their dual-provider setup ([ADR-0003](adr/ADR-0003-module-owned-dbcontexts-and-postgresql-schemas.md)).
3. **Fiscal Period Granularity**: 12 monthly periods per `FiscalYear` plus an optional Period 13 adjustment period ([ADR-0011](adr/ADR-0011-document-numbering-fiscal-calendar-and-tax-components.md)).
4. **Tax Engine Scope**: Multiple tax components supported per document line ([ADR-0011](adr/ADR-0011-document-numbering-fiscal-calendar-and-tax-components.md)).
5. **Document Numbering**: Unique, concurrency-safe numbering; gapless numbering is not promised without a separate requirement ([ADR-0011](adr/ADR-0011-document-numbering-fiscal-calendar-and-tax-components.md)).
