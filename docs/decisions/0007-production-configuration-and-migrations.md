# ADR-0007: Production Configuration, Migration Strategy and Readiness

- **Status:** Accepted
- **Date:** 2026-12-05

## Context

The architecture audit found three problems:
- `appsettings.Production.json` shipped default PostgreSQL credentials (`postgres`/`postgres`).
- Readiness only checked connectivity.
- No safe way to apply migrations in production was defined. Applying migrations at application startup races when several instances start together, and it requires the application account to have DDL rights.

## Decision

### Configuration and secrets
- Committed `appsettings*.json` files contain **no credentials**. `appsettings.Production.json` only selects `"Provider": "PostgreSQL"`.
- The connection string must come from one of these sources:
  - the environment variable `Database__ConnectionString`;
  - a key-per-file secret named `Database__ConnectionString`, read from `/run/secrets` (Docker/Kubernetes secrets) or from `OPENERP_SECRETS_PATH`;
  - any other ASP.NET Core configuration source, such as user secrets in development.
- **Fail fast**: `AddDatabaseInfrastructure` validates `Database:Provider` and `Database:ConnectionString` while services are registered. If either is missing or invalid, it throws an `InvalidOperationException` that explains how to supply them, and the host never starts. Values are read again from `IOptions<DatabaseOptions>` when a context is resolved, so later configuration sources still apply.

### Migration strategy
- `Database:AutoMigrateOnStartup` defaults to `false`. Only `appsettings.Development.json` enables it.
- Production migrations are applied **out-of-band, before deploying the new application version**, using one of these artifacts:
  1. **EF migration bundles** (`dotnet ef migrations bundle`), one per module context and provider. A bundle is a self-contained executable run as a deployment job or init container: `./identity-postgres-bundle --connection "$MIGRATION_CONNECTION"`. It takes EF's migration lock and is safe to re-run.
  2. **Idempotent SQL scripts** (`dotnet ef migrations script --idempotent`) for PostgreSQL. A DBA can review them and apply them with `psql`. Re-applying a script is a no-op. EF Core does not support idempotent scripts for SQLite, so SQLite deployments use the bundle or startup migration.
- The CI workflow runs `eng/ci/migrations.sh`. The script discovers every module context that has migrations from its model snapshot, so a new module needs no workflow changes. It then:
  - generates the PostgreSQL idempotent script and the PostgreSQL and SQLite bundles for every module context;
  - applies each of them **twice** to fresh databases;
  - publishes them as build artifacts.
- The migration account may hold DDL rights, while the application runtime account needs only DML rights.

### Health endpoints
- `/health/live` (tag `live`) checks only that the process is running. It never touches the database, so an orchestrator does not restart healthy pods during a database outage.
- `/health/ready` (tag `ready`) runs `DatabaseHealthCheck` for every registered module context. It reports **Unhealthy (HTTP 503)** in these cases:
  - the database cannot be reached;
  - any module has pending migrations.

  The response lists affected modules by schema name and never includes exception messages or connection details.
- `/health` aggregates all checks.

## Consequences

### Positive
- There are no credentials in source control. A misconfigured deployment fails immediately with an actionable message instead of attempting default credentials.
- Rolling deployments do not route traffic to instances whose schema is behind.
- Migrations are reviewed, repeatable and decoupled from application start-up.

### Negative / Risks
- Deployments need an explicit migration step: a job, an init container, or a manual script.
- Readiness checks query migration history for every module on each probe. This is cheap today; if probe frequency or module count grows, it can be cached.
