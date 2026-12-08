# ADR-0008: Modular React + TypeScript Frontend Architecture

- **Status**: Accepted
- **Date**: 2026-12-06

## Context
The frontend must support 8 ERP modules with complex multi-line forms (orders, invoices, journal entries), paginated tables, and permission-aware navigation.

## Alternatives Considered
1. **Server-rendered Razor/Blazor**: Rejected; React + TypeScript is an approved product decision and `OpenERPBuilderKit` provides a Vite + React 19 + TypeScript shell.
2. **Redux Toolkit + custom fetchers**: Excessive boilerplate for CRUD/server-state ERP workflows.
3. **Feature-aligned React 19 + TanStack Query v5 + React Router v7 + React Hook Form + Zod**: Clean separation of server state and form validation.

## Decision
Organize `frontend/src/features/<module>/` to mirror the 8 backend modules, using **TanStack Query v5** for server state, **React Hook Form + Zod** for forms/validation, and permission-gated routes/navigation.

## Consequences
- **Positive**: High developer velocity, type-safe form schemas, automatic token refresh and RFC 7807 `ProblemDetails` handling in `httpClient`.
- **Negative**: Adds `react-hook-form` and `zod` dependencies to `OpenERPBuilderKit`'s minimal `package.json`.
