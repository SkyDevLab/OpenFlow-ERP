# Frontend Architecture (React + TypeScript)

## 1. Stack & Dependency Rationale

- **React 19 + TypeScript + Vite:** Fast local HMR, strict type-checking, and clean production static bundles.
- **React Router (`react-router-dom`):** Declarative nested layouts (`AppShell`), route-level protection (`ProtectedRoute`), and breadcrumb integration.
- **TanStack Query (`@tanstack/react-query`):** Adopted for **server state** (caching, request deduplication, `AbortSignal` cancellation, loading/error states) so we do not need Redux, Zustand, or custom global stores. Authentication state is held in a focused `AuthContext`.

## 2. Authentication & Security Model

- **In-Memory Access Tokens:** JWT access tokens are stored exclusively in `HttpClient` memory—never in `localStorage` or `sessionStorage`.
- **HttpOnly Refresh Cookies:** The browser manages the `openerp_refresh_token` `HttpOnly; SameSite=Strict` cookie (`credentials: 'include'`). JavaScript never reads the refresh token.
- **Silent Session Restore & Single-Flight Refresh:** On initial load, `AuthProvider` calls `POST /api/v1/identity/auth/refresh`. During active use, concurrent `401` responses share a single in-flight refresh promise and retry once, while `403 Forbidden` never triggers a refresh.

## 3. Modular Feature Structure

Business modules live under `frontend/src/features/<module>/` (currently `auth`, `dashboard`, `inventory`, `system`), enabling future `sales`, `purchasing`, and `crm` modules to be added independently. UI permission checks (`usePermission`, `PermissionGate`) only tailor navigation and buttons; backend `.RequirePermission(...)` policies remain authoritative.
