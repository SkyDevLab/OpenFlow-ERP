# ADR-0001: Modular Monolith over Microservices

- **Status**: Accepted
- **Date**: 2026-12-06

## Context
OpenFlow ERP is a self-hosted, single-company general-purpose ERP for SMBs, deployed via Docker Compose. Core workflows (Order-to-Cash, Procure-to-Pay) require strong transactional consistency across Sales, Purchasing, Inventory, and Accounting.

## Alternatives Considered
1. **Microservices with distributed messaging (Kafka/RabbitMQ) and Saga orchestration**: High operational overhead for SMB self-hosting, eventual consistency UX complexity, and distributed debugging burden.
2. **Unstructured Monolith (single DbContext, shared domain models)**: Fast initially, but rapidly degrades into tight coupling where Accounting and Inventory invariants are bypassed.
3. **Modular Monolith on ASP.NET Core 10**: Single deployable process with strict compile-time `.Contracts` boundaries, module-owned `DbContext`s, and automated architecture tests.

## Decision
Adopt a **Modular Monolith** architecture on ASP.NET Core 10 and .NET 10, enforcing module isolation via `.Contracts` assemblies and `DependencyRulesTests`.

## Consequences
- **Positive**: Single Docker Compose deployment, ACID transactions across modules via a single PostgreSQL instance, zero network serialization overhead for internal calls, low operational complexity for SMBs.
- **Negative**: All modules scale together as one API process; requires discipline and CI architecture tests to prevent boundary erosion.
