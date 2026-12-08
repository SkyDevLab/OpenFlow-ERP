# ADR-0003: Module-Owned DbContexts and PostgreSQL Schemas

- **Status**: Accepted
- **Date**: 2026-12-06

## Context
In a modular monolith, sharing a single `DbContext` or allowing cross-module SQL foreign keys creates hidden coupling and blocks independent module evolution.

## Alternatives Considered
1. **Single shared `AppDbContext`**: Violates module ownership; makes boundary enforcement impossible.
2. **Separate PostgreSQL databases per module**: Prevents single-database atomic transactions and complicates self-hosted backups/restores.
3. **One `internal` `ModuleDbContext` per module with its own PostgreSQL schema**: Enforced by `ModuleDbContext.EnsureModuleOwnership` and `DependencyRulesTests`, with independent `__EFMigrationsHistory` per schema.

## Decision
Each of the 8 modules owns an `internal` `ModuleDbContext` mapped to a dedicated PostgreSQL schema (`identity`, `organization`, `catalog`, `inventory`, `purchasing`, `sales`, `accounting`, `system`).

- **PostgreSQL is the only supported production database.** `DatabaseOptions.ValidateForEnvironment` fails fast if `Database:Provider=Sqlite` is configured outside Development/Test, `AddModuleDbContext` registers only `Postgres*DbContext` when `Database:Provider=PostgreSQL`, and `DependencyRulesTests` enforces `appsettings.Production.json` and new modules against accidental SQLite production registration.
- **SQLite is strictly a test provider** for `ApiWebApplicationFactory` integration test parity. Inherited `Identity` and `Inventory`, plus `Catalog` (whose contracts `Inventory` consumes during SQLite integration tests), retain `Sqlite*DbContext` for test parity only. All other new modules (`Organization`, `Purchasing`, `Sales`, `Accounting`, `System`) define `Postgres*DbContext` only.
- Critical `Catalog` and `Inventory` integration tests (`PostgresCatalogTests`, `PostgresInventoryTests`) must run against a live PostgreSQL instance in CI (`OPENERP_REQUIRE_POSTGRES_TESTS=true`).
- Cross-module relationships use `Guid` IDs + `.Contracts` validation, never SQL foreign keys.

## Consequences
- **Positive**: Clean schema boundaries, independent module migrations, single PostgreSQL backup/restore unit, and compile-time/runtime protection against cross-module entity leakage.
- **Negative**: Cross-module queries require `.Contracts` service calls or read projections rather than direct EF `.Include()` joins across schemas.
