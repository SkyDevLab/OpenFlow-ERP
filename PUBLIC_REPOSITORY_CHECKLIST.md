# OpenFlow ERP — Public vs. Private Repository Checklist

This checklist defines what is safe and valuable to keep public in `SkyDevLab/OpenFlow-ERP` versus what must remain private or be sanitized.

---

## Keep Public (Safe & Valuable for Open Source)

- **Source Code & Architecture**
  - `src/**` (`.NET 10` modular monolith backend, AI engine, module integrations)
  - `frontend/**` (React + TypeScript SaaS UI, Vitest tests, `frontend/nginx.conf`, `frontend/.env.example`)
  - `tests/**` (Unit, Architecture, HTTP/SQLite, and PostgreSQL integration tests using disposable test credentials)
- **Deployment & Operations Templates**
  - `Dockerfile`, `frontend/Dockerfile`, `docker-compose.yml`
  - `.env.example` (contains only placeholder variable names and instructions, no real secrets)
  - `src/OpenFlowErp.Api/appsettings.json` (after clearing `Assistant:ModelPath` default)
  - `src/OpenFlowErp.Api/appsettings.Development.json` (local dev ports only)
  - `eng/backup/backup-postgres.sh`, `eng/backup/restore-postgres.sh`, `eng/ci/migrations.sh`
- **Public Documentation, Community & Website**
  - `README.md`, `LICENSE`, `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md`, `SECURITY.md`
  - `.github/ISSUE_TEMPLATE/*`, `.github/PULL_REQUEST_TEMPLATE.md`, `.github/workflows/*`
  - `docs/architecture/**`, `docs/decisions/**`, `docs/deployment/**`, `docs/assistant/**`, `docs/PROJECT_ARCHITECTURE_AND_STRUCTURE.md`
  - `docs/assets/*.jpg` and `website/**` (clean, cropped UI screenshots, `robots.txt`, `sitemap.xml`, `llms.txt`)
- **Ordinary Contributor Attribution**
  - Git commit history (`Skyrunner-Dev-ops`) and GitHub Discussions/Issues.

---

## Keep Private (Never Commit to Git)

- **Environment & Secret Files**
  - `.env`, `.env.local`, `.env.*.local` (real `POSTGRES_PASSWORD`, `IDENTITY_JWT_SIGNING_KEY`, `IDENTITY_BOOTSTRAP_ADMIN_PASSWORD`)
  - Mounted secret files (`/run/secrets/*`) and TLS certificates/private keys (`*.pem`, `*.key`, `*.pfx`, `*.p12`, `*.crt`)
- **Production Data & Backups**
  - PostgreSQL backup archives (`backups/`, `*.dump`, `*.sql`, `*.bak`)
  - Customer, supplier, employee, or financial transaction exports
- **Local AI Model Binaries & Machine-Specific Config**
  - `*.gguf` model weights (provide download instructions only)
  - Personal machine paths (`C:\Users\<username>\...`, `/home/<username>/...`) and local IDE settings (`.vs/`, `.vscode/` user-specific files)

---

## Modify / Sanitize Before Keeping Public

| File | Action | Reason |
| --- | --- | --- |
| `src/OpenFlowErp.Api/appsettings.json` | Replace `ModelPath` with `""` | Remove `C:\Users\suraj\...` developer path |
| `src/OpenFlowErp.Modules.Assistant/AssistantOptions.cs` | Replace `ModelPath` default with `""` | Remove `C:\Users\suraj\...` developer path |
| `docs/stabilization/INFRASTRUCTURE_VALIDATION_REPORT.md` | Replace `C:\Users\suraj\...` & `file:///` link with relative paths | Remove developer workstation path and disk details |
| `docker-compose.yml` | Enable `ReverseProxy__UseForwardedHeaders=true`, remove `extra_hosts` from `migrator`, bind `127.0.0.1` or document TLS proxy | Fix proxy IP handling & container hardening |
| `frontend/nginx.conf` | Repeat security headers in `location /assets/` | Preserve CSP & Permissions-Policy on static assets |
| `.github/workflows/ci.yml` & `pages.yml` | Pin actions to commit SHAs | Supply-chain hardening |
