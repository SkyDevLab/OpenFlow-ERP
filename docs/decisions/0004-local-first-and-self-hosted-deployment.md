# ADR-0004: Local-First and Self-Hosted Deployment

- **Status:** Proposed
- **Date:** 2026-12-05

## Context

Many businesses and developers evaluating open-source ERP/CRM kits want full control over their data, infrastructure, and customization without vendor lock-in or mandatory cloud SaaS dependencies.

## Decision

OpenFlowErp will prioritize **local-first development and self-hosted deployment** as first-class citizens:
- Running locally should require minimal setup (e.g., `dotnet run` with SQLite).
- Self-hosted production deployment will be supported via **Docker and Docker Compose** (application container + PostgreSQL).
- Core functionality must not depend on proprietary cloud services.

## Consequences

### Positive
- **Data sovereignty & privacy**: Organizations can host on-premises, on a VPS, or in a private cloud.
- **Predictable costs**: No mandatory per-seat SaaS fees or cloud-vendor lock-in.
- **Developer ergonomics**: Fast local feedback loop without requiring cloud emulators.

### Negative / Risks
- **Self-managed operations**: Adopters are responsible for backups, TLS termination, and upgrades (which we will mitigate with clear Docker Compose templates and documentation in Milestone 7).
