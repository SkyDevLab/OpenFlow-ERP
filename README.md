# OpenFlow ERP

[![CI](https://github.com/SkyDevLab/OpenFlow-ERP/actions/workflows/ci.yml/badge.svg)](https://github.com/SkyDevLab/OpenFlow-ERP/actions/workflows/ci.yml)
[![Docs & Website](https://github.com/SkyDevLab/OpenFlow-ERP/actions/workflows/pages.yml/badge.svg)](https://skydevlab.github.io/OpenFlow-ERP/)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4.svg)](https://dotnet.microsoft.com/)
[![React + TypeScript](https://img.shields.io/badge/Frontend-React%20%2B%20TypeScript-61DAFB.svg)](https://react.dev/)
[![PostgreSQL 17](https://img.shields.io/badge/Database-PostgreSQL%2017-4169E1.svg)](https://www.postgresql.org/)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

**OpenFlow ERP** is a self-hosted, open-source **.NET 10 Modular Monolith ERP** with a **React + TypeScript** SaaS UI, **PostgreSQL 17** schema-isolated persistence, and a **Modular Local AI Intelligence Engine** (`Lite` deterministic C# + optional `Qwen3-0.6B` local GGUF inference).

🌐 **Website & Docs:** https://skydevlab.github.io/OpenFlow-ERP/  
💬 **Discussions:** https://github.com/SkyDevLab/OpenFlow-ERP/discussions  
🔒 **Security Policy:** [SECURITY.md](SECURITY.md) · 🤝 **Contributing:** [CONTRIBUTING.md](CONTRIBUTING.md)

---

## Key Capabilities

### Business Modules
| Module | Schema | Key Capabilities |
| --- | --- | --- |
| **Identity & Access** | `identity` | Users, Roles, granular RBAC permissions, JWT + refresh token rotation, security audit logs |
| **Organization** | `organization` | Company profile & settings, base currency lock, fiscal years/periods, concurrency-safe number sequences |
| **Catalog** | `catalog` | Products, hierarchical categories, Units of Measure with decimal precision safeguards |
| **Inventory** | `inventory` | Warehouses, storage locations, opening stock, receipts, issues, transfers, Moving Average Cost (MAC) valuation & ledger |
| **Purchasing & AP** | `purchasing` | Suppliers, Purchase Orders, Goods Receipts, Purchase Bills, Supplier Payments & multi-bill allocations |
| **Sales & AR** | `sales` | Customers, Quotations, Sales Orders, Deliveries, Sales Invoices, Customer Payments & allocations |
| **Accounting** | `accounting` | Chart of Accounts, control accounts, balanced double-entry Journal Entries, reversals, General Ledger & Trial Balance |
| **AI Assistant** | *(read-only)* | Module-aware natural-language ERP assistant (`Hybrid`, `Lite`, `Smart`, and `FreeChat`) with `Ctrl+/` global drawer |

### Modular Local AI Intelligence Engine
- **Mode A — Lite (Deterministic C#):** Zero-dependency intent detection, synonym/misspelling matching, date/period & limit extraction (`< 100 ms`).
- **Mode B — Smart (Local NLP):** Optional local `llama-server` / Ollama integration (tested with `Qwen3-0.6B-Q4_K_M.gguf`, thinking disabled, compact JSON `QueryPlan`, zero cloud APIs, automatic Lite fallback).
- **FreeChat:** Conversational replies for general/non-business prompts while keeping strict read-only, allowlisted `QueryPlanValidator` + `IPermissionChecker` enforcement on all ERP data queries.
- **Actionable Drill-Downs:** Clickable table rows (`RowLinks`) and `ActionUrl` buttons navigate directly to ERP records.

---

## Quick Start (Docker Compose — Recommended)

```bash
git clone https://github.com/SkyDevLab/OpenFlow-ERP.git
cd OpenFlow-ERP
cp .env.example .env
# Edit .env and set strong POSTGRES_PASSWORD, IDENTITY_JWT_SIGNING_KEY,
# BOOTSTRAP_ENABLED=true, IDENTITY_BOOTSTRAP_ADMIN_ENABLED=true, and admin credentials
docker compose up -d --build
```

Open **http://localhost:8080** in your browser.

> Production migrations run out-of-band via the `migrator` container (`--migrate`); `Database__AutoMigrateOnStartup` is disabled on the `api` container.

### Optional: Enable Local Qwen3 0.6B Smart Mode
Download `Qwen3-0.6B-Q4_K_M.gguf` and serve it locally via `llama.cpp` (`llama-server`):

```powershell
llama-server -m "C:\path\to\Qwen3-0.6B-Q4_K_M.gguf" --host 0.0.0.0 --port 8085 -c 2048
```

`docker-compose.yml` is preconfigured to connect `api` to `http://host.docker.internal:8085/v1/chat/completions`.

---

## Local Development

```powershell
# Backend build & tests
dotnet format OpenFlowErp.sln --verify-no-changes
dotnet build OpenFlowErp.sln -c Release
dotnet test tests/OpenFlowErp.Tests.Unit/OpenFlowErp.Tests.Unit.csproj -c Release --no-build
dotnet test tests/OpenFlowErp.Tests.Architecture/OpenFlowErp.Tests.Architecture.csproj -c Release --no-build

# Frontend build & tests
cd frontend
npm ci
npm run build
npm test -- --run
```

---

## Architecture, Operations & Documentation

- [Complete Project Structure & Rebuild Blueprint](docs/PROJECT_ARCHITECTURE_AND_STRUCTURE.md)
- [Architecture Overview & ADRs](docs/architecture/README.md)
- [Docker Self-Hosted Deployment](docs/deployment/docker-self-hosted.md) & [First-Run Bootstrap](docs/deployment/first-run-bootstrap.md)
- [AI Assistant Knowledge & Restrictions](docs/assistant/Instructions.md)
- **PostgreSQL Backup & Restore:**
  ```bash
  bash eng/backup/backup-postgres.sh ./backups
  bash eng/backup/restore-postgres.sh ./backups/<dump-file>.dump --yes
  ```

---

## Community, Security & Contributing

- **Questions & Ideas:** Start a thread in [GitHub Discussions](https://github.com/SkyDevLab/OpenFlow-ERP/discussions).
- **Bugs & Features:** Open an issue using our [Issue Templates](.github/ISSUE_TEMPLATE/config.yml).
- **Pull Requests:** Follow [CONTRIBUTING.md](CONTRIBUTING.md) and [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md).
- **Security Issues:** Do **not** open a public issue — please follow [SECURITY.md](SECURITY.md).

## License

MIT — see [LICENSE](LICENSE).
