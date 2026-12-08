# ADR-0001: Modular Monolith versus Microservices

- **Status:** Proposed
- **Date:** 2026-12-05

## Context

OpenFlowErp is an ERP and CRM starter kit targeting small-to-medium businesses, consultancies, and .NET teams building custom business applications. ERP and CRM domains span multiple capabilities (Inventory, Purchasing, Sales, Identity) that need clear boundaries to remain maintainable as features grow.

We need to decide whether the starter kit's backend should be structured as a distributed microservices architecture or a modular monolith.

## Decision

We will adopt a **Modular Monolith** architecture on ASP.NET Core 10.

Each business domain will be implemented as an isolated module with strict dependency rules (communicating only through public `Contracts` or in-process events), all hosted within a single deployable ASP.NET Core process.

## Consequences

### Positive
- **Lower operational complexity**: Single process to build, debug, test, and deploy—ideal for a starter kit and self-hosted SMB environments.
- **Strong consistency**: ACID transactions within a single database are straightforward without distributed sagas or two-phase commits.
- **Zero network overhead**: Cross-module calls are in-process.
- **Future extraction path**: Clean module boundaries allow extracting a module into a separate service later if scaling demands it.

### Negative / Risks
- **Discipline required**: Without enforcement (e.g., architecture tests), developers may accidentally couple module internals.
- **Shared runtime**: A memory leak or unhandled crash in one module affects the entire host process.
