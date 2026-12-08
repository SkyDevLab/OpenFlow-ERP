# Security & Deployment Hardening Guide

OpenFlowErp uses **JWT Bearer access tokens** (in-memory on the planned React SPA), **rotating SHA-256-hashed opaque refresh tokens** (`HttpOnly; SameSite=Strict; Secure` cookies for browsers, plus an explicit `/api/v1/identity/auth/refresh/token` endpoint for non-browser clients), and **permission-based RBAC** ([ADR-0009](../decisions/0009-jwt-and-refresh-token-authentication.md), [ADR-0010](../decisions/0010-module-owned-permission-registration.md)).

---

## 1. Production Secrets & JWT Signing Keys

Never commit secrets or example passwords to `appsettings.*.json` or source control. Supply secrets via **environment variables** or **mounted secret files** (`/run/secrets` or `OPENERP_SECRETS_PATH`).

- **JWT Signing Key (Required in Production):**
  - Environment variable: `Identity__Jwt__SigningKey`
  - Must be at least **32 bytes (256 bits)** for HS256.
  - Application startup **fails fast** in non-development environments if `SigningKey` is missing or shorter than 32 bytes.
- **Database Connection String:**
  - `Database__Provider=PostgreSQL`
  - `Database__ConnectionString=<your-postgres-connection-string>`

---

## 2. Provisioning the Initial Administrator

OpenFlowErp has **no public administrator registration endpoint** and ships **no default password**.

To provision the first administrator on a fresh database:
1. Enable bootstrap temporarily via environment variables or mounted secrets:
   - `Identity__BootstrapAdmin__Enabled=true`
   - `Identity__BootstrapAdmin__Email=<admin-email>`
   - `Identity__BootstrapAdmin__DisplayName=<admin-name>`
   - `Identity__BootstrapAdmin__Password=<strong-unique-password>`
2. Start the application once (after migrations have been applied). `IdentityAdminService` creates the `Administrator` system role (with all registered permissions) and the initial user **only when `identity.users` is empty**.
3. Remove `Identity__BootstrapAdmin__*` environment variables/secrets after initial provisioning.

Password policy requires at least 12 characters with uppercase, lowercase, digit, special character, and no email local-part substring.

---

## 3. CORS Configuration

Configure explicit allowed origins for the React frontend or API consumers:

- `Cors__AllowedOrigins__0=https://erp.yourdomain.com`
- Wildcard `*` is **rejected at startup** because credentialed requests (`AllowCredentials`) are enabled for `HttpOnly` refresh cookies.
- Development defaults (`appsettings.Development.json`) allow `http://localhost:5173` and `http://localhost:3000`.

---

## 4. HTTPS, HSTS, and Trusted Reverse Proxies

- In non-development environments, **HSTS** and **HTTPS redirection** (`Security__RequireHttpsRedirection=true`) are enabled by default, and refresh cookies always set `Secure = true`.
- When running behind a TLS-terminating reverse proxy (Nginx, Caddy, Envoy, cloud load balancer):
  - Set `ReverseProxy__UseForwardedHeaders=true`
  - Explicitly list trusted proxy IPs or CIDR ranges:
    - `ReverseProxy__KnownProxies__0=<proxy-ip>`
    - `ReverseProxy__KnownNetworks__0=<proxy-cidr>`
  - Non-development startup **fails fast** if `UseForwardedHeaders=true` with no `KnownProxies` or `KnownNetworks` configured, preventing spoofed `X-Forwarded-*` headers.

---

## 5. Users, Roles & Permissions Workflow

1. **Authenticate:** `POST /api/v1/identity/auth/login` returns a short-lived `Bearer` access token and sets the `openerp_refresh_token` `HttpOnly` cookie.
2. **Discover Permissions:** `GET /api/v1/identity/permissions` (requires `identity.roles.read`) lists all active module-registered permissions.
3. **Create & Configure Roles:**
   - `POST /api/v1/identity/roles` (`identity.roles.manage`)
   - `PUT /api/v1/identity/roles/{id}/permissions` (`identity.roles.manage`)
4. **Create Users & Assign Roles:**
   - `POST /api/v1/identity/users` (`identity.users.manage`)
   - `PUT /api/v1/identity/users/{id}/roles` (`identity.roles.assign`)

---

## 6. Protecting Future Modules

Every new business module (e.g., Sales, Purchasing, CRM) must:
1. Implement `IPermissionProvider` from `OpenFlowErp.Core.Security` (all permission codes prefixed with `<module>.`).
2. Apply `.RequirePermission(...)` from `OpenFlowErp.Infrastructure.Security` to every endpoint (no anonymous business endpoints, no hardcoded role-name checks).
3. Never reference `OpenFlowErp.Modules.Identity` directly.
