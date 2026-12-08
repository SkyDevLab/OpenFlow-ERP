# Frontend Architecture — OpenFlow ERP

The frontend is a **React 19 + TypeScript** SPA built with **Vite 6**, **React Router 7**, and **TanStack Query 5**, extending the `OpenERPBuilderKit/frontend` foundation.

## 1. Application Structure (Module-Aligned)

```text
frontend/src/
├── api/                  # Typed HTTP client, auth refresh interceptor, problem-details parser
├── app/                  # App.tsx, AppProviders (QueryClient, AuthProvider, Toast/ErrorBoundary), router.tsx
├── auth/                 # AuthContext, useAuth, usePermission, ProtectedRoute, PermissionGate
├── components/           # Shared UI primitives (DataTable, FormField, PageHeader, StatusBadge, ConfirmDialog)
├── layouts/              # AppShell (sidebar, topbar, breadcrumbs), permission-filtered navigation config
├── features/             # Business modules matching backend modules 1:1
│   ├── auth/
│   ├── dashboard/
│   ├── organization/
│   ├── catalog/
│   ├── inventory/
│   ├── purchasing/
│   ├── sales/
│   ├── accounting/
│   └── system/
├── styles/               # Design tokens (CSS variables), global styles
└── test/                 # Vitest + Testing Library setup and component/integration tests
```

## 2. Routing & Permission-Aware Navigation

- **Protected Routes**: All authenticated app routes sit under `<ProtectedRoute>` inside `<AppShell>`.
- **Permission-Gated Routes & UI**:
  - Route definitions carry a `requiredPermission` metadata field.
  - Sidebar navigation (`layouts/navigation.ts`) filters sections and links dynamically using `usePermission()`, hiding modules/actions the user cannot access.
  - Action buttons (e.g., *Post Invoice*, *Close Period*, *Reverse Entry*) use `<PermissionGate permission="...">` so unauthorized actions are hidden or disabled consistently with backend RBAC.

## 3. API Integration & State Management

- **Server State**: Managed exclusively by **TanStack Query v5** (`useQuery`, `useMutation`, `queryClient.invalidateQueries`). Query keys follow `['module', 'resource', filters]`.
- **HTTP Client (`api/httpClient.ts`)**:
  - Attaches `Authorization: Bearer <accessToken>` from in-memory auth state.
  - Automatically queues and refreshes expired access tokens once via `/api/identity/refresh` before failing to login.
  - Sends `Idempotency-Key` (UUIDv4) headers on critical financial and stock posting mutations.
  - Parses RFC 7807 `ProblemDetails` (`title`, `detail`, `status`, `errors`) into typed `ApiError` objects.
- **Client/UI State**: Local React state (`useState`/`useReducer`) and URL search params (`useSearchParams`) for table pagination, sorting, and filters. No heavy global Redux store needed.

## 4. Forms, Validation & Table Conventions

- **Forms & Validation**: Standardized on **React Hook Form + Zod** (to be added in Phase 1).
  - Schemas mirror backend DTO constraints (required fields, decimal precision, non-negative quantities, balanced debit/credit lines in Journal Entry editor).
  - Server-side `400`/`422` validation errors map directly to form field errors via `setError`.
- **Tables**: Standardized `<DataTable>` component supporting:
  - Server-side pagination (`page`, `pageSize`, `totalCount`), sorting, and search/filter bar.
  - Right-aligned tabular numerals (`font-variant-numeric: tabular-nums`) for all quantities and monetary amounts.
  - Consistent empty, loading (skeleton), and error retry states.

## 5. UI Design Principles & Error Handling

- **Clarity & Density**: Clean, high-contrast business UI suitable for data-heavy ERP workflows (multi-line orders, invoices, journal entries) with keyboard-friendly navigation.
- **Safe Destructive/Irreversible Actions**: Posting an invoice, posting a journal entry, or closing a fiscal period requires an explicit confirmation dialog summarizing financial/stock impact.
- **Error Boundaries**: Top-level and route-level React Error Boundaries catch unexpected render errors; API errors surface via inline form/banner alerts or non-intrusive toast notifications without losing unsaved form input.
