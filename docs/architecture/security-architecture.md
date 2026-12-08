# Security Architecture — OpenFlow ERP

OpenFlow ERP inherits and extends the security architecture verified in `OpenERPBuilderKit`.

## 1. Authentication & Token Lifecycle

- **JWT Bearer Access Tokens (`HS256`)**:
  - Short-lived (default 15 minutes), signed via `JwtSigningKeyProvider`.
  - In non-development environments, `Identity:Jwt:SigningKey` **must** be >= 32 bytes (256 bits) and provided via environment variables or mounted secrets; startup fails fast otherwise.
  - Claims include `sub` (UserId), `email`, `name`, `jti`, and `security_stamp`.
- **Refresh Tokens**:
  - Opaque cryptographically random tokens stored as SHA-256 hashes (`TokenHasher`) in `identity.refresh_tokens`.
  - **Rotation on Use**: Every refresh revokes the previous token (`RevokedAtUtc`, `ReplacedByTokenId`) and issues a new pair. Reusing a revoked token revokes the entire token family and logs a security event.
- **Session Invalidation via `SecurityStamp`**:
  - Password changes, password resets, user deactivation, and role changes rotate `UserAccount.SecurityStamp` and invalidate `IUserAuthorizationCache`.

## 2. Password Security

- **Hashing**: `Pbkdf2PasswordService` wrapping ASP.NET Core `PasswordHasher<UserAccount>` (PBKDF2 with HMAC-SHA256/SHA512, per-user salt).
- **Policy**: Configurable via `Identity:Security` — minimum length (default >= 10–12 in production), max length 128, uppercase/lowercase/digit/special character requirements, and rejection of passwords containing the user's email local-part.
- **Timing Attack Mitigation**: `VerifyPassword` performs a dummy hash verification when a user is not found or has no password hash.
- **Account Lockout**: `AccessFailedCount` increments on failed login; exceeding threshold sets `LockoutEndUtc` for a cooldown window.

## 3. Roles, Permissions & API Authorization

- **Permission Naming**: `^[a-z][a-z0-9_]{0,39}(\.[a-z][a-z0-9_]{0,39}){1,3}$`, prefixed with owning module (`identity.*`, `organization.*`, `catalog.*`, `inventory.*`, `purchasing.*`, `sales.*`, `accounting.*`, `system.*`).
- **Fail-Closed Policy Enforcement**:
  - `PermissionAuthorizationHandler` evaluates `PermissionAuthorizationRequirement` via `IPermissionChecker` (backed by `IdentityPermissionChecker` + `IMemoryCache`).
  - Unauthenticated requests, missing checkers, or missing permissions fail closed (`401`/`403`).
  - Every module endpoint must declare `.RequireAuthorization(PermissionPolicyConstants.For(permission))` — verified in CI by `EndpointAuthorizationTests`.
- **Separation of Duties (SoD) Recommendations**:
  - Default seeded roles: `Administrator`, `Accountant`, `SalesClerk`, `PurchasingClerk`, `WarehouseOperator`, `Viewer`.
  - Sensitive accounting actions (`accounting.periods.close`, `accounting.periods.post_soft_closed`, `accounting.entries.reverse`) are distinct permissions from routine operational entry.

## 4. Audit Requirements

- **Identity Security Audit (`identity.security_audit_logs`)**: Login success/failure, lockout, password change/reset, role assignment, user activation/deactivation.
- **Accounting Audit (`accounting.accounting_audit_logs`)**: Journal entry posting, reversal, period soft/hard close, year-end close, CoA/tax changes.
- **Operational Traceability**: `EntityBase` `CreatedAtUtc` / `UpdatedAtUtc` maintained by `AuditTimestampsInterceptor`, plus `CreatedByUserId` / `PostedByUserId` on financial and stock documents.

## 5. Secrets Management, Rate Limiting & API Hardening

- **Secrets**: Loaded via environment variables (`Identity__Jwt__SigningKey`, `Database__ConnectionString`) or Docker/Kubernetes secret files (`OPENERP_SECRETS_PATH`, default `/run/secrets`) via `AddKeyPerFile`. Never committed to git.
- **Rate Limiting**: Fixed-window IP rate limiter (`AuthRateLimitPolicy`, default 20 req/min) on `/api/identity/login`, `/api/identity/refresh`, `/api/identity/forgot-password`, `/api/identity/reset-password`; configurable for reverse-proxy `X-Forwarded-For` when `ReverseProxy:UseForwardedHeaders` is enabled with explicit `KnownProxies`/`KnownNetworks`.
- **Transport & Headers**: HTTPS redirection + HSTS in non-development (behind TLS-terminating reverse proxy), strict CORS allowlist validated eagerly at startup (`ValidateApiSecurityOptions()`).
- **Administrative Security**: Initial admin bootstrap uses `Identity:Bootstrap` environment config (only when zero users exist), requires immediate password rotation or strong initial secret, and `System` diagnostic endpoints require `system.*` permissions.
