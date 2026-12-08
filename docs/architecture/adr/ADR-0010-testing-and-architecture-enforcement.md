# ADR-0010: Multi-Layer Testing & Automated Architecture Enforcement

- **Status**: Accepted
- **Date**: 2026-12-06

## Context
Modular monoliths and ERP accounting/inventory engines fail silently if boundaries erode or financial/concurrency invariants are only tested manually.

## Alternatives Considered
1. **Unit tests only with InMemory/SQLite mocks**: Misses PostgreSQL concurrency, constraint, and cross-module transaction behavior.
2. **Manual QA before releases**: Too slow and error-prone for double-entry accounting and stock concurrency.
3. **Multi-layer automated suite**: Unit + Architecture (`DependencyRulesTests`, `EndpointAuthorizationTests`) + PostgreSQL Integration + Accounting Invariant + Inventory Concurrency + Playwright E2E + Docker Compose smoke tests.

## Decision
Extend `OpenERPBuilderKit`'s xUnit Unit, Architecture, and PostgreSQL Integration test suites to all 8 modules, adding dedicated **Accounting Invariant**, **Inventory Concurrency**, **Playwright E2E**, and **Docker Compose** CI verification.

## Consequences
- **Positive**: Architectural boundaries and financial/stock invariants are continuously verified on every PR.
- **Negative**: CI requires a PostgreSQL service container and Docker build step, slightly increasing pipeline duration.
