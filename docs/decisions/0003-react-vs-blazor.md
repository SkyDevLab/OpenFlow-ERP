# ADR-0003: React versus Blazor for the Administration Dashboard

- **Status:** Proposed
- **Date:** 2026-12-05

## Context

OpenFlowErp requires a modern, responsive administration dashboard for ERP and CRM workflows (tables, forms, filtering, dashboards, role-based navigation). In the .NET ecosystem, both **Blazor** (Server / WebAssembly / Auto) and **React + TypeScript** are viable options.

## Decision

We will build the administration dashboard using **React + TypeScript**, communicating with the ASP.NET Core backend via a REST + OpenAPI contract.

## Consequences

### Positive
- **Broad ecosystem & talent pool**: React + TypeScript has a massive ecosystem of mature UI component libraries, data grids, and form tooling well-suited for data-heavy ERP screens.
- **Strict API decoupling**: Forces the backend to expose a clean, well-documented REST + OpenAPI surface that can also be consumed by mobile apps, external integrations, or third-party clients.
- **Independent frontend tooling**: Frontend developers can iterate using standard Node/Vite workflows without needing deep ASP.NET rendering knowledge.

### Negative / Risks
- **Two-language stack**: Contributors and adopters must work with both C# and TypeScript.
- **Contract synchronization**: API DTOs and TypeScript types must stay in sync (mitigated by OpenAPI type generation).
