# ADR-0006: Module-Owned Persistence

- **Status:** Accepted
- **Date:** 2026-12-05
- **Supersedes:** The central `AppDbContext` and Infrastructure-owned migrations introduced in Milestone 2.

## Context

Milestone 2 introduced a single abstract `AppDbContext` (with `SqliteAppDbContext`/`PostgresAppDbContext`) in `OpenFlowErp.Infrastructure`. It discovered entity configurations from module assemblies, and all migrations lived in Infrastructure. An architecture audit found that this contradicts the modular-monolith rules in ADR-0001 and the architecture documentation:

- Infrastructure owned every module's schema history, so adding or removing a module changed a shared migration stream.
- EF Core caches the model per `DbContext` type for the whole process, so a host with a different module set reused or invalidated a model it did not build. Since EF Core 9, `PendingModelChangesWarning` is an error during `Migrate()`, so a different module composition made startup fail.
- One `__EFMigrationsHistory` table mixed the history of all modules.
- SQLite cannot translate comparisons or ordering on `DateTimeOffset` columns.

## Decision

1. **Each module owns its DbContext, entity configurations and migrations.** For example, the Identity module contains `Persistence/IdentityDbContext.cs`, `UserAccountConfiguration`, and `Persistence/Migrations/{Sqlite,Postgres}`. The context and its provider-specific subclasses are `internal`.
2. **One thin provider-specific context per provider.** This follows EF Core's documented "multiple providers" pattern. `IdentityDbContext` (abstract) is derived by `SqliteIdentityDbContext` and `PostgresIdentityDbContext`. Each has its own migrations, model snapshot and model cache entry. Migrations are generated with the module as the migrations project, through design-time factories, so no host configuration or credentials are required.
3. **Isolated migration history per module:**
   - PostgreSQL: `{schema}.__EFMigrationsHistory`, for example `identity.__EFMigrationsHistory`.
   - SQLite: `__EFMigrationsHistory_{schema}`, for example `__EFMigrationsHistory_identity`.
4. **Schema and prefix conventions are applied by the base class:**
   - PostgreSQL: each module uses its own schema as the default schema (`identity.users`).
   - SQLite has no schemas, so table names get a `{schema}_` prefix (`identity_users`).
   - Module configurations use plain table names (`ToTable("users")`).
5. **A small, non-generic `ModuleDbContext` base class in Infrastructure.** It is the only persistence abstraction modules derive from. It:
   - requires `Schema` and `ConfigureModel`;
   - seals `OnModelCreating` so conventions cannot be bypassed;
   - applies the schema or prefix convention;
   - rejects entity types from other modules' assemblies (data ownership);
   - stores `DateTimeOffset` as UTC ticks (`INTEGER`) on SQLite only, which makes comparisons and ordering translate to SQL. PostgreSQL keeps native `timestamptz`.

   Shared persistence services sit alongside it: `AddModuleDbContext<TContext, TSqlite, TPostgres>(configuration, schema)`, `ModuleDatabaseMigrator`, the readiness `DatabaseHealthCheck`, `AuditTimestampsInterceptor`, and `ModuleDesignTimeDbContextFactory<T>`.
6. **Cross-module data access is prohibited.** Modules expose data only through `*.Contracts` assemblies (DTOs, interfaces, integration events). Architecture tests enforce the following:
   - module persistence types are not public;
   - module contexts map only their own entities into their own schema or prefix;
   - modules reference other modules only through `.Contracts`.

### Evaluation: is a generic provider-aware `ModuleDbContext<TSelf>` appropriate?

We considered these options:
- **A generic, provider-aware base** that chooses conventions from the provider at runtime and generates per-provider subclasses through generics or source generation.
- **A single context per module with runtime provider switching.**
- **The chosen option:** a thin non-generic base plus two explicit provider subclasses.

A single context type cannot hold two migration sets or two model snapshots, and EF's model cache is keyed by context type. Per-provider types are therefore required. A generic base would add no capability over a non-generic one, because the provider is already discoverable from `Database.ProviderName`. It would cost type-parameter noise in every module and confuse `dotnet ef` context discovery. The chosen design costs each module about 10 lines (two sealed subclasses and two design-time factories), and the code is explicit and easy to read.

## Consequences

### Positive
- Modules can be added, removed or upgraded independently. Each has its own migration stream, history table and model cache.
- Hosts with any module composition migrate deterministically. There is no shared snapshot to drift.
- `DateTimeOffset` queries behave identically on both providers (UTC instant semantics).
- Ownership rules are enforced at runtime (model build) and in CI (architecture tests).

### Negative / Risks
- Two migrations per model change (one per provider). CI and unit tests run `HasPendingModelChanges()` for both providers, so a forgotten migration fails the build.
- Cross-module transactions need explicit coordination (shared connection or outbox) when they are introduced. Today no module needs them.
- `ExecuteUpdate`/`ExecuteDelete` bypass the audit interceptor and must set timestamps explicitly.
- SQLite stores `DateTimeOffset` as ticks, so ad-hoc SQL against SQLite sees integers rather than ISO strings.
- **Breaking change for pre-release local databases.** Databases created by the Milestone 2 central migrations have an `identity_users` table (SQLite) or `public.identity_users` (PostgreSQL) tracked in the shared `__EFMigrationsHistory`. These must be deleted or recreated. No released data exists.
