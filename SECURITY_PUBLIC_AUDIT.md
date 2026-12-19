# OpenFlow ERP — Public Repository Security & Privacy Audit

**Repository:** `https://github.com/SkyDevLab/OpenFlow-ERP`  
**Website:** `https://skydevlab.github.io/OpenFlow-ERP/`  
**Audit Date:** 2026-12-19  
**Audit Scope:** Read-only inspection of all 593 tracked files, full Git history (`git rev-list --all`), GitHub repository security settings, backend (.NET 10), frontend (React + TypeScript), AI Assistant, Docker/deployment configs, CI/CD workflows, and public docs/screenshots.

---

## Executive Summary

- **Critical Findings:** **0** — No production secrets, private keys, `.env` files, database dumps, or customer data were found in the current repository or anywhere in Git history.
- **High Findings:** **1** — Bundled Docker Compose / Nginx deployment serves traffic over cleartext HTTP (`8080`) with HTTPS redirection disabled by default.
- **Medium Findings:** **5** — Reverse-proxy forwarded-headers mismatch (affecting auth rate limiting and audit IP logging), AI `QueryPlanValidator` `SortBy` allowlist gap, AI `FreeChat` prompt injection / unfiltered module metadata in prompt, missing AI endpoint rate limiting, and unpinned GitHub Actions tags.
- **Low Findings:** **6** — Hardcoded developer local Windows path (`C:\Users\suraj\...`), workstation details in stabilization report, unescaped JSON string interpolation in role audit logs, unauthenticated `/` / `/api/v1/identity/status` / `/health/ready` endpoints, Nginx `/assets/` header override, `host-gateway` on `migrator`, and missing Dependabot/CodeQL/GitHub Secret Scanning.

---

## 1. Critical Findings

*None discovered.*

Full-history scans (`git log --all --full-history` and `git rev-list --all`) confirmed that `.env`, private keys (`BEGIN ... PRIVATE KEY`), cloud/GitHub/AI tokens (`AKIA...`, `ghp_...`, `sk-...`), and database backups (`.dump`, `.bak`) were **never committed**.

---

## 2. High Findings

### H-1: Cleartext HTTP Exposure & Disabled HTTPS Redirection in Bundled Deployment
- **Severity:** High
- **Exact File Paths:**
  - `docker-compose.yml` (lines 42, 79, 109–110)
  - `frontend/nginx.conf` (lines 1–2)
  - `.env.example` (lines 41, 45)
- **Git Commit Hash:** Current `main` (introduced in `bdf8617`)
- **Description:** The bundled Compose stack listens on plain HTTP (`8080`) and sets `API_REQUIRE_HTTPS_REDIRECTION:-false`. Because `api` runs with `ASPNETCORE_ENVIRONMENT=Production`, `IdentityEndpoints.cs` sets `Secure = true` on the `openerp_refresh_token` cookie, which also breaks refresh-token cookies over non-localhost HTTP.
- **Why It Matters:** Deploying the Compose stack directly onto a public or LAN network without an external TLS-terminating reverse proxy exposes credentials, JWT bearer tokens, and ERP business data in cleartext.
- **Visible Publicly:** Yes
- **Recommended Action:** **8. Restrict deployment access** & **10. Update public documentation** (bind `FRONTEND_PORT` to `127.0.0.1:8080` by default or document mandatory TLS reverse-proxy termination in front of `frontend`).
- **Secret Rotation Necessary:** No
- **Git History Rewriting Necessary:** No

---

## 3. Medium Findings

### M-1: Reverse-Proxy Forwarded Headers Disabled (`RemoteIpAddress` Spoofing / Global Auth Rate-Limit DoS)
- **Severity:** Medium
- **Exact File Paths:**
  - `docker-compose.yml` (lines 56–97)
  - `src/OpenFlowErp.Api/appsettings.Production.json` (lines 16–20)
  - `frontend/nginx.conf` (lines 22–25)
  - `src/OpenFlowErp.Modules.Identity/IdentityModule.cs` (lines 84–96)
  - `src/OpenFlowErp.Modules.Identity/Endpoints/IdentityEndpoints.cs` (lines 332–333)
- **Git Commit Hash:** Current `main`
- **Description:** Nginx sets `X-Real-IP` and `X-Forwarded-For`, but `appsettings.Production.json` sets `ReverseProxy:UseForwardedHeaders` to `false` and `docker-compose.yml` does not enable it. As a result, `HttpContext.Connection.RemoteIpAddress` is always the `frontend` container's Docker bridge IP.
- **Why It Matters:** (1) `AuthRateLimitPolicy` (`20 req/min` per IP) buckets all users behind Nginx into one counter, allowing a single unauthenticated client to trigger a global login DoS. (2) `SecurityAuditLog` records the Nginx container IP instead of the real client IP.
- **Visible Publicly:** Yes
- **Recommended Action:** **9. Improve security implementation** (enable `ReverseProxy__UseForwardedHeaders=true` in `docker-compose.yml` with `KnownNetworks` restricted to the Docker bridge subnet, and have Nginx overwrite `X-Forwarded-For` with `$remote_addr`).
- **Secret Rotation Necessary:** No
- **Git History Rewriting Necessary:** No

### M-2: Unvalidated `SortBy` Field & Weak `ContainsForbiddenSql` Blocklist in `QueryPlanValidator`
- **Severity:** Medium
- **Exact File Paths:** `src/OpenFlowErp.Modules.Assistant/Application/QueryPlanValidator.cs` (lines 14–25, 153–162, 193–209)
- **Git Commit Hash:** Current `main` (`1aff82d`)
- **Description:** `Filters` and `GroupBy` are validated against per-intent allowlists, but `SortBy` is only checked with `ContainsForbiddenSql` (a substring blocklist requiring trailing spaces like `"SELECT "`). Currently mitigated because existing `IModuleQueryHandler`s use static EF Core LINQ lambdas, not dynamic `SortBy`.
- **Why It Matters:** Any future module handler that passes `SortBy` into dynamic sorting or SQL would lack allowlist enforcement.
- **Visible Publicly:** Yes
- **Recommended Action:** **9. Improve security implementation** (add `AllowedSortFields` to `SupportedIntentMetadata` and enforce allowlist validation in `QueryPlanValidator`).
- **Secret Rotation Necessary:** No
- **Git History Rewriting Necessary:** No

### M-3: Prompt Injection & Unfiltered Module Metadata in AI `FreeChat` / `LocalNlpQueryProvider`
- **Severity:** Medium
- **Exact File Paths:**
  - `src/OpenFlowErp.Modules.Assistant/Application/AssistantOrchestrator.cs` (lines 218–251)
  - `src/OpenFlowErp.Modules.Assistant/Application/LocalNlpQueryProvider.cs` (lines 65, 242–262, 328–362, 381–382)
- **Git Commit Hash:** Current `main` (`1aff82d`)
- **Description:** When `LocalNlpQueryProvider` does not return a `QueryPlan` in `Hybrid`/`Smart` modes, `AssistantOrchestrator` falls back to `GenerateConversationalReplyAsync` (`FreeChat`), sending raw user text to the LLM. Additionally, `BuildCompactSystemPrompt` includes all enabled modules regardless of `context.UserPermissions` (though data execution itself is permission-checked).
- **Why It Matters:** Authenticated users with `Assistant.Query` can use prompt injection in `FreeChat` to elicit unintended conversational output or enumerate enabled modules they lack permission to query.
- **Visible Publicly:** Yes
- **Recommended Action:** **9. Improve security implementation** (filter `BuildCompactSystemPrompt` modules/intents by `context.UserPermissions`, enforce input length limits, and constrain `FreeChat` system instructions).
- **Secret Rotation Necessary:** No
- **Git History Rewriting Necessary:** No

### M-4: Missing Rate Limiting & Input Length Cap on AI Assistant Endpoint
- **Severity:** Medium
- **Exact File Paths:** `src/OpenFlowErp.Modules.Assistant/Endpoints/AssistantEndpoints.cs` (lines 20–29)
- **Git Commit Hash:** Current `main` (`1aff82d`)
- **Description:** `POST /api/assistant/query` has no per-user rate-limiting policy and no maximum `Question` length validation, while `LocalNlpQueryProvider` allows 15–30s timeouts per call.
- **Why It Matters:** An authenticated user with `Assistant.Query` can saturate the local LLM (`llama-server`) and API worker threads.
- **Visible Publicly:** Yes
- **Recommended Action:** **9. Improve security implementation** (add a per-user rate limit and maximum `Question` length validation).
- **Secret Rotation Necessary:** No
- **Git History Rewriting Necessary:** No

### M-5: Unpinned GitHub Actions (Mutable Version Tags)
- **Severity:** Medium
- **Exact File Paths:**
  - `.github/workflows/ci.yml` (lines 39, 42, 105, 108)
  - `.github/workflows/pages.yml` (lines 28, 31, 34, 39)
- **Git Commit Hash:** Current `main` (`bdf8617`, `1aff82d`)
- **Description:** Third-party actions (`actions/checkout@v4`, `actions/setup-dotnet@v4`, `actions/setup-node@v4`, `actions/configure-pages@v5`, `actions/upload-pages-artifact@v3`, `actions/deploy-pages@v4`) use mutable major tags rather than immutable 40-character commit SHAs.
- **Why It Matters:** Standard supply-chain hardening for public repositories; compromises of upstream tags could affect CI/Pages builds.
- **Visible Publicly:** Yes
- **Recommended Action:** **9. Improve security implementation** (pin actions to full commit SHAs with version comments).
- **Secret Rotation Necessary:** No
- **Git History Rewriting Necessary:** No

---

## 4. Low Findings

### L-1: Hardcoded Developer Windows Path in AI Configuration Defaults
- **Severity:** Low
- **Exact File Paths:**
  - `src/OpenFlowErp.Api/appsettings.json` (line 20: `"ModelPath": "C:\\Users\\suraj\\Downloads\\Qwen3-0.6B-Q4_K_M.gguf"`)
  - `src/OpenFlowErp.Modules.Assistant/AssistantOptions.cs` (line 19: `public string ModelPath { get; set; } = @"C:\Users\suraj\Downloads\Qwen3-0.6B-Q4_K_M.gguf";`)
- **Git Commit Hash:** `1aff82d`
- **Description:** Exposes a local Windows username (`suraj`) and personal `Downloads` path in default configuration.
- **Why It Matters:** Leaks developer machine path information and is non-portable for other contributors/deployments.
- **Visible Publicly:** Yes
- **Recommended Action:** **2. Replace with a safe placeholder** (set default `ModelPath` to `""` and configure via `Assistant__ModelPath` env var).
- **Secret Rotation Necessary:** No
- **Git History Rewriting Necessary:** No

### L-2: Developer Workstation Path & Disk Details in Validation Report
- **Severity:** Low
- **Exact File Paths:** `docs/stabilization/INFRASTRUCTURE_VALIDATION_REPORT.md` (lines 14–25, 62)
- **Git Commit Hash:** `7177357` / `44e7ab2`
- **Description:** Contains `C:\Users\suraj\source\repos\OpenFlow ERP`, a `file:///c:/Users/suraj/...` link, Windows OS build number, and local disk space metrics.
- **Why It Matters:** Unnecessary disclosure of developer workstation details.
- **Visible Publicly:** Yes
- **Recommended Action:** **10. Update public documentation** (replace absolute local paths with relative repo paths).
- **Secret Rotation Necessary:** No
- **Git History Rewriting Necessary:** No

### L-3: Unescaped JSON String Interpolation in `SecurityAuditLog.DetailsJson`
- **Severity:** Low
- **Exact File Paths:** `src/OpenFlowErp.Modules.Identity/Application/IdentityAdminService.cs` (lines 260, 278, 315)
- **Git Commit Hash:** Current `main`
- **Description:** `CreateRoleAsync`, `UpdateRoleAsync`, and `AssignRolePermissionsAsync` build `detailsJson` with `$"{\"role\":\"{role.Name}\"}"` instead of `JsonSerializer.Serialize`.
- **Why It Matters:** Role names with quotes/backslashes can produce malformed audit JSON.
- **Visible Publicly:** Yes
- **Recommended Action:** **9. Improve security implementation** (use `JsonSerializer.Serialize(new { role = role.Name })`).
- **Secret Rotation Necessary:** No
- **Git History Rewriting Necessary:** No

### L-4: Unauthenticated Metadata & Readiness Endpoints
- **Severity:** Low
- **Exact File Paths:**
  - `src/OpenFlowErp.Api/Program.cs` (lines 140–165)
  - `src/OpenFlowErp.Modules.Identity/Endpoints/IdentityEndpoints.cs` (lines 23–31)
  - `src/OpenFlowErp.Infrastructure/Persistence/DatabaseHealthCheck.cs` (lines 37, 44, 49)
- **Git Commit Hash:** Current `main`
- **Description:** `GET /`, `GET /api/v1/identity/status`, `/health`, and `/health/ready` do not require authorization and disclose module names, versions, schema names, and pending migration counts.
- **Why It Matters:** Gives unauthenticated reconnaissance details about internal modules and migration state.
- **Visible Publicly:** Yes
- **Recommended Action:** **9. Improve security implementation** (keep `/health/live` public for probes; require auth or internal-only access for `/health/ready`, `/`, and `/api/v1/identity/status`).
- **Secret Rotation Necessary:** No
- **Git History Rewriting Necessary:** No

### L-5: Nginx `/assets/` Block Drops `Content-Security-Policy` & `Permissions-Policy`
- **Severity:** Low
- **Exact File Paths:** `frontend/nginx.conf` (lines 12–16, 42–49)
- **Git Commit Hash:** Current `main`
- **Description:** Defining `add_header` inside `location /assets/` overrides `server`-level `add_header` directives in Nginx, omitting `Content-Security-Policy` and `Permissions-Policy` on `/assets/*`. Also `style-src` includes `'unsafe-inline'`.
- **Why It Matters:** Weakens HTTP security header consistency on static assets.
- **Visible Publicly:** Yes
- **Recommended Action:** **9. Improve security implementation** (re-declare security headers inside `location /assets/` or use a shared Nginx snippet).
- **Secret Rotation Necessary:** No
- **Git History Rewriting Necessary:** No

### L-6: `host-gateway` Exposure on `migrator` & Missing GitHub Security Automation
- **Severity:** Low
- **Exact File Paths:**
  - `docker-compose.yml` (lines 49–50)
  - `.github/` (missing `dependabot.yml`, CodeQL workflow; GitHub Secret Scanning & Dependabot Security Updates currently `disabled` in repo settings)
- **Git Commit Hash:** Current `main` (`1aff82d`, `bdf8617`)
- **Description:** `migrator` has `extra_hosts: host.docker.internal:host-gateway` despite not calling any host AI service. Additionally, GitHub Secret Scanning, Push Protection, Dependabot, and CodeQL are not enabled.
- **Why It Matters:** Minimizes blast radius and ensures automated dependency/secret alerts on a public repo.
- **Visible Publicly:** Yes
- **Recommended Action:** **9. Improve security implementation** (remove `extra_hosts` from `migrator`, add `.github/dependabot.yml` + CodeQL, and enable GitHub Secret Scanning & Push Protection in repo settings).
- **Secret Rotation Necessary:** No
- **Git History Rewriting Necessary:** No

---

## 5. Historical Commits & Credential Rotation Summary

- **Historical Commits with Exposed Secrets:** **None.** (Commits `1aff82d` and `7177357`/`44e7ab2` contain only developer machine paths `C:\Users\suraj\...`, not credentials.)
- **Credentials Requiring Rotation:** **None** from repository history. (Keep local `.env` private and never commit it; `.gitignore` already excludes `.env`.)
- **Verified Safe Controls:**
  - In-memory JWT access tokens on frontend (zero `localStorage`/`sessionStorage` token storage).
  - HttpOnly `SameSite=Strict` rotating SHA-256 refresh tokens with replay-family revocation.
  - PBKDF2 password hashing with constant-time dummy verification.
  - Parameterized SQL everywhere; no raw SQL concatenation.
  - Non-root Docker containers with `no-new-privileges:true` and PostgreSQL port `5432` unexposed.
  - Cleanly cropped public screenshots with zero personal account info or browser chrome.
