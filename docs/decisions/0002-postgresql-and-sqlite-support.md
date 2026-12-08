# ADR-0002: PostgreSQL and SQLite Support

- **Status:** Accepted (implemented in Milestone 2; refined by [ADR-0006](0006-module-owned-persistence.md) and [ADR-0007](0007-production-configuration-and-migrations.md))
- **Date:** 2026-12-05

## Context

Adopters of OpenFlowErp have two distinct usage modes:
1. **Local evaluation, development, and lightweight single-node setups**, where installing and configuring an external database server adds friction.
2. **Production multi-user ERP/CRM deployments**, which require robust concurrency, indexing, backup tooling, and schema isolation.

## Decision

We will support **both SQLite and PostgreSQL** via Entity Framework Core:
- **SQLite** as the zero-configuration default for local development, quick demos, and automated tests.
- **PostgreSQL** as the recommended database for production and Docker Compose deployments.

## Consequences

### Positive
- **Fast onboarding**: Developers can clone/scaffold and run the application immediately with SQLite without external dependencies.
- **Production readiness**: PostgreSQL provides enterprise-grade reliability, concurrency, and schema support.

### Negative / Risks
- **Provider differences**: SQLite lacks native database schemas (requiring table-prefix conventions or provider-specific model configuration) and has different concurrency/type behavior (e.g., `decimal`, `DateTimeOffset`) than PostgreSQL.
- **Migration maintenance**: Supporting two providers requires either provider-specific migration assemblies or careful shared migration design, which must be validated in CI during Milestone 2.

## Resolution (Milestone 2.1)

- Each module keeps **provider-specific migration sets** in its own assembly, generated from one thin context per provider. See [ADR-0006](0006-module-owned-persistence.md).
- SQLite has no schemas, so it uses `{module}_` table prefixes. PostgreSQL uses one schema per module.
- `DateTimeOffset` is stored as UTC ticks on SQLite so comparisons and ordering translate, and as `timestamptz` on PostgreSQL.
- CI runs real integration tests against both providers (a PostgreSQL 17 service container) and checks that both migration sets match the model.
