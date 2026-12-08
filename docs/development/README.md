# Development Guide

> **Status:** Milestone 2.1 — Architecture Corrections.
> The .NET 10 backend foundation, EF Core 10 database infrastructure (SQLite & PostgreSQL), health checks, and xUnit test suites are in place. The React + TypeScript dashboard and ERP/CRM business modules are planned for later milestones.

---

## Repository Layout

```text
OpenFlowErp/
├── .github/                              # Issue templates, PR template, CI workflow
├── docs/
│   ├── architecture/                     # System architecture documentation
│   ├── decisions/                        # Architecture Decision Records (ADRs)
│   └── development/                      # Developer & contributor guides
├── samples/                              # Future reference applications built with the kit
├── src/
│   ├── OpenFlowErp.Api/            # ASP.NET Core 10 host, OpenAPI, health checks
│   ├── OpenFlowErp.Core/           # IModule, ModuleDescriptor, EntityBase (no framework deps)
│   ├── OpenFlowErp.Infrastructure/ # ModuleDbContext base, interceptors, health checks, module wiring
│   └── OpenFlowErp.Modules.Identity/ # Identity module: own DbContext + SQLite/PostgreSQL migrations
├── templates/                            # Future `dotnet new` and VS template definitions
├── tests/
│   ├── OpenFlowErp.Tests.Unit/     # xUnit unit tests
│   ├── OpenFlowErp.Tests.Integration/ # WebApplicationFactory, SQLite and PostgreSQL tests
│   └── OpenFlowErp.Tests.Architecture/ # Dependency and module-boundary rules
├── Directory.Build.props                 # Shared .NET 10 build settings
├── Directory.Packages.props              # Central package version management
├── OpenFlowErp.sln                 # Solution file
├── .editorconfig                         # Code style and formatting rules
└── .gitignore
```

---

## Prerequisites

- **.NET 10 SDK** (`10.0.x`)
- **PostgreSQL** (optional — SQLite is the default for local development)

---

## Running the Application

### Default (SQLite)

SQLite is configured by default in `appsettings.json` and `appsettings.Development.json`, with automatic migration on startup enabled:

```bash
dotnet restore OpenFlowErp.sln
dotnet run --project src/OpenFlowErp.Api
```

Once running in `Development` mode:
- **Application info**: `GET /`
- **Identity module status**: `GET /api/v1/identity/status`
- **Health checks**: `GET /health`, `GET /health/live`, `GET /health/ready`
- **OpenAPI document**: `GET /openapi/v1.json`

### Using PostgreSQL

Supply the provider and connection string through environment variables, user secrets, or another configuration source. Never put credentials in `appsettings*.json`.

```bash
export Database__Provider=PostgreSQL
export Database__ConnectionString="Host=localhost;Port=5432;Database=openerp;Username=<user>;Password=<password>"
dotnet run --project src/OpenFlowErp.Api
```

### Production configuration

`appsettings.Production.json` only selects PostgreSQL and contains no connection string. The host **fails at startup** if `Database:ConnectionString` is not supplied through one of these sources:

- the environment variable `Database__ConnectionString`;
- a key-per-file secret named `Database__ConnectionString` in `/run/secrets` (or the directory given by `OPENERP_SECRETS_PATH`).

`Database:AutoMigrateOnStartup` is `false` outside Development. Apply migrations before deploying (see below). `/health/ready` returns 503 while migrations are pending or the database is unreachable. `/health/live` does not check the database.

> **Upgrading a Milestone 2 development database:** table names and migration history moved to module-owned tables ([ADR-0006](../decisions/0006-module-owned-persistence.md)). Delete `openerp.dev.db` (or recreate the PostgreSQL database) once.

---

## Building, Formatting, and Testing

```bash
dotnet restore OpenFlowErp.sln
dotnet format OpenFlowErp.sln --verify-no-changes
dotnet build OpenFlowErp.sln -c Release
dotnet test OpenFlowErp.sln -c Release
```

Package versions are managed centrally in `Directory.Packages.props`. Do not add `Version` attributes to `PackageReference` items.

PostgreSQL integration tests (`tests/OpenFlowErp.Tests.Integration/Postgres`) need a server whose account can create databases. Each test class creates and drops its own database.

- If `OPENERP_TEST_POSTGRES_CONNECTION` is not set, they are reported as **skipped**.
- Set `OPENERP_REQUIRE_POSTGRES_TESTS=true` to make a missing server a failure, as CI does.

```bash
docker run -d --name openerp-pg -e POSTGRES_USER=openerp -e POSTGRES_PASSWORD=<local-password> -p 5432:5432 postgres:17
export OPENERP_TEST_POSTGRES_CONNECTION="Host=localhost;Port=5432;Database=postgres;Username=openerp;Password=<local-password>"
export OPENERP_REQUIRE_POSTGRES_TESTS=true
dotnet test OpenFlowErp.sln -c Release
```

---

## EF Core Migrations

Each module owns its migrations. For each module there is one context per provider:

- `src/OpenFlowErp.Modules.<Module>/Persistence/Migrations/Sqlite` for `Sqlite<Module>DbContext`;
- `src/OpenFlowErp.Modules.<Module>/Persistence/Migrations/Postgres` for `Postgres<Module>DbContext`.

Design-time factories in the module build the contexts, so no database or credentials are needed to add a migration. **Always add the migration for both providers.** Unit tests fail when either provider's model has pending changes.

```bash
dotnet tool restore

dotnet ef migrations add <MigrationName> \
  --project src/OpenFlowErp.Modules.Identity \
  --startup-project src/OpenFlowErp.Api \
  --context SqliteIdentityDbContext \
  --output-dir Persistence/Migrations/Sqlite

dotnet ef migrations add <MigrationName> \
  --project src/OpenFlowErp.Modules.Identity \
  --startup-project src/OpenFlowErp.Api \
  --context PostgresIdentityDbContext \
  --output-dir Persistence/Migrations/Postgres
```

### Applying migrations in production

See [ADR-0007](../decisions/0007-production-configuration-and-migrations.md). Both artifacts are safe to re-run.

```bash
# PostgreSQL: reviewable idempotent SQL script
dotnet ef migrations script --idempotent \
  --project src/OpenFlowErp.Modules.Identity --startup-project src/OpenFlowErp.Api \
  --context PostgresIdentityDbContext --output identity-postgres.sql
psql "$MIGRATION_CONNECTION" -v ON_ERROR_STOP=1 -f identity-postgres.sql

# PostgreSQL or SQLite: self-contained migration bundle
dotnet ef migrations bundle --self-contained -r linux-x64 \
  --project src/OpenFlowErp.Modules.Identity --startup-project src/OpenFlowErp.Api \
  --context PostgresIdentityDbContext --output identity-postgres-bundle
./identity-postgres-bundle --connection "$MIGRATION_CONNECTION"
```

EF Core does not support idempotent scripts for SQLite. Use the bundle (context `SqliteIdentityDbContext`) or startup migration instead.

CI generates and validates these artifacts for **every** module with `eng/ci/migrations.sh`. Contexts are discovered from `src/OpenFlowErp.Modules.*/**/Migrations/{Sqlite,Postgres}/*ModelSnapshot.cs`, so keep that folder layout. Run it locally from Git Bash or Linux after a Release build:

```bash
RUNTIME_ID=linux-x64 bash eng/ci/migrations.sh generate artifacts/migrations
PGHOST=localhost PGUSER=<user> PGPASSWORD=<password> bash eng/ci/migrations.sh validate artifacts/migrations
```

Avoid running `dotnet ef` commands without `--context` against the Api startup project. EF enumerates every registered context's options, and the inactive provider's context refuses to configure.