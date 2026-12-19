# OpenFlow ERP — Prioritized Remediation Plan

**Status:** Pending user review and approval. No files have been modified by this plan.

---

## Phase 1 — Quick Privacy & Config Cleanup (Low Risk, Immediate)

1. **Remove Developer Machine Paths (`L-1`, `L-2`)**
   - `src/OpenFlowErp.Api/appsettings.json`: Set `"ModelPath": ""`.
   - `src/OpenFlowErp.Modules.Assistant/AssistantOptions.cs`: Set `public string ModelPath { get; set; } = string.Empty;`.
   - `docs/stabilization/INFRASTRUCTURE_VALIDATION_REPORT.md`: Replace `C:\Users\suraj\source\repos\OpenFlow ERP`, `file:///c:/Users/suraj/...`, and workstation disk metrics with relative paths.

2. **Docker Compose Proxy & Container Hardening (`H-1`, `M-1`, `L-6`)**
   - `docker-compose.yml`:
     - Remove `extra_hosts` from `migrator`.
     - Add `ReverseProxy__UseForwardedHeaders=true` (and `KnownNetworks` for the Compose bridge subnet) on `api`.
     - Default `FRONTEND_PORT` binding to `127.0.0.1:8080:8080` (with clear override note for reverse-proxy/TLS deployments) and update `docs/deployment/docker-self-hosted.md` with mandatory TLS reverse-proxy guidance.

---

## Phase 2 — Application & AI Security Hardening (Medium / Low)

3. **Fix Nginx Static Asset Security Headers (`L-5`)**
   - `frontend/nginx.conf`: Re-include `Content-Security-Policy` and `Permissions-Policy` inside `location /assets/`, and ensure `X-Forwarded-For` uses `$remote_addr` rather than appending untrusted client headers.

4. **Harden AI Assistant (`M-2`, `M-3`, `M-4`)**
   - `src/OpenFlowErp.Modules.Assistant/Application/QueryPlanValidator.cs` & `src/OpenFlowErp.Core/AI/AssistantContracts.cs`: Add `AllowedSortFields` to `SupportedIntentMetadata` and enforce allowlist validation on `plan.SortBy`.
   - `src/OpenFlowErp.Modules.Assistant/Application/LocalNlpQueryProvider.cs`: Filter `BuildCompactSystemPrompt` modules/intents by `context.UserPermissions` and constrain `FreeChat` prompt boundaries.
   - `src/OpenFlowErp.Modules.Assistant/Endpoints/AssistantEndpoints.cs`: Add per-user rate limiting and maximum `Question` length validation (e.g., 500–1000 chars).

5. **Fix Identity Audit JSON Serialization & Endpoint Auth (`L-3`, `L-4`)**
   - `src/OpenFlowErp.Modules.Identity/Application/IdentityAdminService.cs`: Replace string-interpolated `detailsJson` on lines 260, 278, 315 with `JsonSerializer.Serialize(new { role = role.Name })`.
   - `src/OpenFlowErp.Api/Program.cs` & `IdentityEndpoints.cs`: Keep `/health/live` unauthenticated for Docker/K8s liveness probes; restrict or require authorization on `/`, `/api/v1/identity/status`, and `/health/ready`.

---

## Phase 3 — GitHub Repository & CI/CD Hardening (`M-5`, `L-6`)

6. **Enable GitHub Native Security Features (Repo Settings)**
   - Enable **Secret Scanning**, **Push Protection**, and **Dependabot Security Updates** in GitHub Repository Settings → Code security.

7. **Pin GitHub Actions & Add Dependabot / CodeQL**
   - `.github/workflows/ci.yml` & `.github/workflows/pages.yml`: Pin third-party actions (`checkout`, `setup-dotnet`, `setup-node`, `configure-pages`, `upload-pages-artifact`, `deploy-pages`) to immutable 40-char commit SHAs.
   - Add `.github/dependabot.yml` (NuGet, npm, GitHub Actions, Docker) and a `.github/workflows/codeql.yml` workflow for C# and JavaScript/TypeScript.

---

## Verification After Remediation

- `dotnet format OpenFlowErp.sln --verify-no-changes`
- `dotnet build OpenFlowErp.sln -c Release`
- `dotnet test` (Unit, Architecture, Integration + PostgreSQL 17 CI)
- `cd frontend && npm run build && npm test -- --run`
- `docker compose config --quiet`
