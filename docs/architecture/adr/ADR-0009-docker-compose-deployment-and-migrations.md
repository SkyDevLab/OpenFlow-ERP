# ADR-0009: Docker Compose Deployment & Out-of-Band Migrations

- **Status**: Accepted
- **Date**: 2026-12-06

## Context
Self-hosted SMB users need a simple, reliable deployment mechanism with safe database schema upgrades.

## Alternatives Considered
1. **Kubernetes / Helm charts**: Overengineered for single-company SMB self-hosting.
2. **Auto-migrate on API startup in production**: Risky during rolling restarts or misconfigured deployments; mixes runtime serving with DDL privileges.
3. **3-container Docker Compose (`openflow-db`, `openflow-api`, `openflow-web`) + explicit migration step (`AutoMigrateOnStartup=false` in production)**: Matches `OpenERPBuilderKit`'s production configuration checks.

## Decision
Deploy via **Docker Compose** (PostgreSQL 17, ASP.NET Core 10 API, Nginx + React SPA) with `AutoMigrateOnStartup=false` in production, applying migrations via an explicit migration command/container before traffic is served and gating `/health/ready` on zero pending migrations.

## Consequences
- **Positive**: Predictable upgrades, clean rollback via `pg_dump`/`pg_restore`, minimal operational footprint.
- **Negative**: Operators must run the documented migration step during upgrades (automated in helper scripts/compose profiles).
