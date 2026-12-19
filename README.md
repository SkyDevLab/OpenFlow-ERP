<div align="center">

# OpenFlow ERP

**Self-Hosted .NET 10 Modular Monolith ERP · React + TypeScript SaaS UI · PostgreSQL 17 · Local AI Engine**

[![CI](https://github.com/SkyDevLab/OpenFlow-ERP/actions/workflows/ci.yml/badge.svg)](https://github.com/SkyDevLab/OpenFlow-ERP/actions/workflows/ci.yml)
[![Website & Docs](https://github.com/SkyDevLab/OpenFlow-ERP/actions/workflows/pages.yml/badge.svg)](https://skydevlab.github.io/OpenFlow-ERP/)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![React + TypeScript](https://img.shields.io/badge/React-TypeScript-3178C6?logo=react&logoColor=white)](https://react.dev/)
[![PostgreSQL 17](https://img.shields.io/badge/PostgreSQL-17-4169E1?logo=postgresql&logoColor=white)](https://www.postgresql.org/)
[![License: MIT](https://img.shields.io/badge/License-MIT-10B981.svg)](LICENSE)

[**Live Website**](https://skydevlab.github.io/OpenFlow-ERP/) · [**Discussions**](https://github.com/SkyDevLab/OpenFlow-ERP/discussions) · [**Architecture Blueprint**](docs/PROJECT_ARCHITECTURE_AND_STRUCTURE.md) · [**Security Policy**](SECURITY.md) · [**Contributing**](CONTRIBUTING.md)

<br />

<img src="docs/assets/dashboard-overview.jpg" alt="OpenFlow ERP Executive Dashboard" width="100%" />

</div>

---

## Why OpenFlow ERP?

OpenFlow ERP is built for teams that want **full ownership of their business data** without sacrificing modern SaaS ergonomics or paying per-seat cloud AI fees:

- **Strict Modular Monolith:** 8 isolated business & intelligence modules communicating through explicit contracts and a shared `IModuleTransactionCoordinator` — verified by automated architecture tests.
- **PostgreSQL 17 Schema Isolation:** Separate schemas (`identity`, `organization`, `catalog`, `inventory`, `purchasing`, `sales`, `accounting`), out-of-band migrations, and Moving Average Cost (MAC) inventory valuation.
- **Double-Entry Financial Integrity:** Balanced journals, immutable posted ledgers, fiscal period locks, idempotent payments, and real-time General Ledger & Trial Balance.
- **Built-in Local AI (`Ctrl+/`):** Runs offline in deterministic **Lite Mode** (`< 100 ms`), optionally pairs with local **Qwen3 0.6B GGUF** (**Smart Mode**) + **FreeChat**, and never generates raw SQL or sends data to paid cloud APIs.

---

## Screenshots

<table>
  <tr>
    <td width="50%" valign="top">
      <h4 align="center">Global AI Assistant Drawer (<code>Ctrl+/</code>)</h4>
      <img src="docs/assets/ai-assistant-drawer.jpg" alt="OpenFlow AI Assistant Drawer" width="100%" />
      <p align="center"><sub>Slide-over assistant on every ERP screen with <b>Hybrid</b>, <b>Lite</b>, and <b>Smart</b> modes, FreeChat greetings, and automatic Lite fallback.</sub></p>
    </td>
    <td width="50%" valign="top">
      <h4 align="center">Full-Page AI Analytics &amp; Clickable Drill-Downs</h4>
      <img src="docs/assets/ai-assistant-fullpage.jpg" alt="OpenFlow Full Page AI Assistant" width="100%" />
      <p align="center"><sub>Structured metrics, tables, and clickable SKU/document links powered by live PostgreSQL queries.</sub></p>
    </td>
  </tr>
</table>

---

## Business Modules

| Module | Schema | Key Capabilities |
| --- | --- | --- |
| **Identity & Access** | `identity` | Users, Roles, granular RBAC permissions, JWT + refresh token rotation, security audit logs |
| **Organization** | `organization` | Company profile & settings, base currency lock, fiscal years/periods, concurrency-safe number sequences |
| **Catalog** | `catalog` | Products, hierarchical categories, Units of Measure with decimal precision safeguards |
| **Inventory** | `inventory` | Warehouses, storage locations, opening stock, receipts, issues, transfers, Moving Average Cost (MAC) valuation & ledger |
| **Purchasing & AP** | `purchasing` | Suppliers, Purchase Orders, Goods Receipts, Purchase Bills, Supplier Payments & multi-bill allocations |
| **Sales & AR** | `sales` | Customers, Quotations, Sales Orders, Deliveries, Sales Invoices, Customer Payments & allocations |
| **Accounting** | `accounting` | Chart of Accounts, control accounts, balanced double-entry Journal Entries, reversals, General Ledger & Trial Balance |
| **AI Assistant** | *(read-only)* | Module-aware natural-language ERP assistant (`Hybrid`, `Lite`, `Smart`, `FreeChat`) with `Ctrl+/` global drawer |

---

## Modular Local AI Intelligence Engine

```text
User Question ─▶ Normalization ─▶ Module Context ─▶ Lite Provider (<100ms)
                                                        │
                     ┌──── High Confidence ─────────────┤
                     ▼                                  ▼ Low Confidence
                 QueryPlan ◀──── Local Qwen3 0.6B (Smart Mode / FreeChat)
                     │
                     ▼
         QueryPlanValidator (Allowlist + Anti-SQL) ─▶ IPermissionChecker ─▶ Module Handler ─▶ React UI
```

- **Mode A — Lite (Deterministic C#):** Zero LLM or GPU needed. Keyword, synonym, misspelling tolerance, date/period & limit extraction.
- **Mode B — Smart (Local NLP):** Optional local `llama-server` / Ollama endpoint (tested with `Qwen3-0.6B-Q4_K_M.gguf`, thinking disabled, compact JSON `QueryPlan`, automatic Lite fallback).
- **FreeChat:** Friendly conversational replies for general/non-business prompts while keeping strict allowlisted validation and RBAC checks on all ERP queries.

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

## Local Development & Verification

```powershell
# Backend format, build & tests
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

## Operations, Architecture & Documentation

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

- **Questions & Ideas:** Join [GitHub Discussions](https://github.com/SkyDevLab/OpenFlow-ERP/discussions).
- **Bugs & Feature Requests:** Use our [Issue Templates](.github/ISSUE_TEMPLATE/config.yml).
- **Pull Requests:** Follow [CONTRIBUTING.md](CONTRIBUTING.md) and [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md).
- **Security Vulnerabilities:** Do **not** open a public issue — please follow [SECURITY.md](SECURITY.md).

## License

MIT — see [LICENSE](LICENSE).
