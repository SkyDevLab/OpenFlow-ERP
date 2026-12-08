# OpenFlow ERP — Phase 0 Architecture Documentation

Welcome to the Phase 0 architecture documentation for **OpenFlow ERP**, an independent, open-source, self-hosted general-purpose ERP for small and medium businesses (SMBs).

> [!IMPORTANT]
> **Phase 0 Scope**: This directory defines the approved product requirements, modular monolith architecture, double-entry accounting design, database design, security model, frontend architecture, Docker Compose deployment, integration patterns, testing strategy, and Architecture Decision Records (ADRs) **prior to Phase 1 implementation**. No application code is implemented in Phase 0.

## Approved Product Decisions

| Decision Area | Approved Choice |
|---|---|
| **Product Name** | OpenFlow ERP |
| **Product Type** | General-purpose ERP |
| **License** | MIT (confirm repository `LICENSE` file before Phase 1 implementation) |
| **Company Architecture** | Single company per installation |
| **Target Audience** | General-purpose small and medium businesses (SMBs) |
| **Accounting Scope** | Complete double-entry accounting |
| **Backend** | ASP.NET Core 10 (.NET 10) |
| **ORM** | Entity Framework Core 10 |
| **Production Database** | PostgreSQL |
| **Frontend** | React + TypeScript |
| **Deployment** | Docker Compose |
| **Architecture** | Modular monolith |
| **Foundation** | `OpenERPBuilderKit` (distributed independently as a .NET template package) |

## Document Map

| Document | Purpose |
|---|---|
| [product-requirements.md](product-requirements.md) | Product vision, personas, business problems, core workflows, functional & non-functional requirements, v1 scope, exclusions, acceptance criteria |
| [system-architecture.md](system-architecture.md) | High-level system architecture, `OpenERPBuilderKit` foundation audit & gap analysis, runtime topology, cross-cutting concerns |
| [module-boundaries.md](module-boundaries.md) | Module catalog (8 modules), responsibilities, persistence ownership, dependency DAG, `.Contracts` rules, architecture test enforcement |
| [domain-model.md](domain-model.md) | Core aggregates, entities, value objects, state machines, and cross-module reference model |
| [database-design.md](database-design.md) | Module-owned `DbContext`s, PostgreSQL schemas, key/precision/date conventions, concurrency, migrations, indexing, FK vs contract rules |
| [accounting-architecture.md](accounting-architecture.md) | Chart of Accounts, fiscal periods, journal entries, GL, AR/AP, payments, taxes, multi-currency/FX, reporting, period close, Sales/Purchasing/Inventory integration |
| [security-architecture.md](security-architecture.md) | Authentication, JWT & refresh token lifecycle, PBKDF2 password security, RBAC permissions, API authorization, auditing, secrets, rate limiting |
| [frontend-architecture.md](frontend-architecture.md) | React + TypeScript app structure, module-aligned features, routing, API client, TanStack Query state, forms/validation, tables, permission-aware UI |
| [deployment-architecture.md](deployment-architecture.md) | Docker Compose topology (API, Frontend, PostgreSQL), volumes, env/secrets, health checks, initial setup, migrations, backup/restore, upgrades |
| [integration-patterns.md](integration-patterns.md) | Pure `.Contracts` interfaces, shared-connection PostgreSQL transaction coordinator, transactional outbox, idempotency, retries, failure handling |
| [testing-strategy.md](testing-strategy.md) | Unit, architecture, integration (PostgreSQL), functional/E2E, cross-module workflow, accounting invariant, inventory concurrency, and Docker tests |
| [adr/README.md](adr/README.md) | Architecture Decision Record (ADR) register and index |

## High-Level Module Architecture

```mermaid
flowchart TB
    Api["OpenFlowErp.Api (Composition Root)"]

    subgraph Modules["Business Modules (Modular Monolith)"]
        Identity["Identity"]
        Organization["Organization"]
        Catalog["Catalog"]
        Accounting["Accounting"]
        Inventory["Inventory"]
        Purchasing["Purchasing"]
        Sales["Sales"]
        System["System Management"]
    end

    Infra["OpenFlowErp.Infrastructure"]
    Core["OpenFlowErp.Core"]

    Api --> Modules
    Api --> Infra
    Modules --> Infra
    Modules --> Core
    Infra --> Core

    Sales -.->|".Contracts"| Accounting
    Sales -.->|".Contracts"| Inventory
    Sales -.->|".Contracts"| Catalog
    Sales -.->|".Contracts"| Organization

    Purchasing -.->|".Contracts"| Accounting
    Purchasing -.->|".Contracts"| Inventory
    Purchasing -.->|".Contracts"| Catalog
    Purchasing -.->|".Contracts"| Organization

    Inventory -.->|".Contracts"| Catalog
    Inventory -.->|".Contracts"| Organization

    Accounting -.->|".Contracts"| Organization
    System -.->|".Contracts"| Organization
    System -.->|".Contracts"| Identity
    System -.->|".Contracts"| Accounting
```

## Phase 1 Entry Criteria

Before Phase 1 implementation begins:
1. Confirm MIT `LICENSE` file in the OpenFlow ERP repository root.
2. Instantiate the solution from `OpenERPBuilderKit` (`dotnet new openerp`) and align project namespaces (`OpenFlowErp.*`).
3. Review and resolve all open items listed in the **Unresolved Decisions** section of [system-architecture.md](system-architecture.md) (and summarized in the Phase 0 delivery report).
