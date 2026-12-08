# OpenFlowErp

[![Status: Early Development](https://img.shields.io/badge/status-early%20development-orange.svg)](#project-status)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

**OpenFlowErp** is an open-source .NET ERP and CRM Starter Kit designed to help developers and businesses build, customize, deploy, and extend ERP and CRM applications without reimplementing core business infrastructure from scratch.

> **Project Status: Early Development**
> OpenFlowErp has completed **Milestone 2.1 (Core Application Infrastructure)**, **Milestone 3.1 (Inventory Management)**, and **Milestone 4 (Identity, Authentication, RBAC & API Security Hardening)** on .NET 10, with SQLite and PostgreSQL support, module-owned persistence, and automated unit, architecture, and integration tests.
> See [Security & Deployment Hardening](docs/security/README.md) for production configuration requirements (JWT signing keys, CORS, HTTPS, and reverse proxies). React Dashboard, Purchasing, Sales/CRM, Docker, and Templates are planned in upcoming milestones.

---

## Table of Contents

- [Project Vision](#project-vision)
- [Problem Being Solved](#problem-being-solved)
- [Intended Users](#intended-users)
- [Planned Features](#planned-features)
- [Technology Stack](#technology-stack)
- [Architecture Overview](#architecture-overview)
- [Installation Vision](#installation-vision)
- [Roadmap](#roadmap)
- [Contributing](#contributing)
- [License](#license)

---

## Project Vision

OpenFlowErp aims to provide a clean, opinionated, and extensible foundation for modern business applications on the .NET platform. Rather than forcing teams into rigid SaaS platforms or overly complex distributed systems, it offers a **modular monolith** starter kit that can be run locally, self-hosted via Docker, and customized directly in C# and TypeScript.

## Problem Being Solved

Building custom ERP or CRM software typically forces teams to repeatedly solve the same foundational problems:

- Multi-module domain organization without tight coupling or premature microservices.
- Role-based authentication, permissions, and auditability.
- Consistent REST APIs with OpenAPI documentation and a modern admin dashboard.
- Flexible database support for both local/lightweight deployments (SQLite) and production workloads (PostgreSQL).
- Repeatable project scaffolding and self-hosted deployment.

OpenFlowErp solves this by providing a well-structured starter kit and template ecosystem with clear architectural boundaries from day one.

## Intended Users

- **.NET Developers & Software Consultancies** building bespoke ERP/CRM solutions for clients.
- **Small and Medium Businesses (SMBs)** seeking a self-hosted, customizable alternative to proprietary SaaS ERPs.
- **Engineering Teams** looking for a practical reference architecture for an ASP.NET Core Modular Monolith paired with a React + TypeScript frontend.

## Implemented & Planned Features

### Implemented
- **Modular Monolith Core & Persistence**: Explicit module registration (`IModule` / `IWebModule`), module-owned `ModuleDbContext`, SQLite & PostgreSQL provider-specific migrations, health checks (`/health`, `/health/live`, `/health/ready`), OpenAPI, and architecture boundary tests.
- **Inventory Management**: Products, categories, units of measure (with decimal precision enforcement), warehouses, storage locations, opening stock, receipts, issues, adjustments, atomic transfers & reversals, idempotency keys, immutable movement ledger, and balance reconciliation. See [Inventory Docs](docs/modules/inventory/domain-design.md).

### Planned
- **ERP & CRM Starter Templates**: `dotnet new` and Visual Studio templates to scaffold new solutions quickly.
- **Purchasing & Supplier Management**: Suppliers, purchase orders, receiving, and basic payables workflows.
- **Sales & Customer Management (CRM)**: Customers, leads/opportunities, quotes, sales orders, and interaction history.
- **Authentication & Authorization**: User management, role-based access control (RBAC), and module-level permissions.
- **Modern React Administration Dashboard**: Responsive TypeScript SPA consuming the backend REST API.
- **Local / Self-Hosted Deployment & Docker Support**: First-class Docker Compose configurations for local and on-premises hosting.

## Technology Stack

| Layer | Planned Technology |
| --- | --- |
| **Backend** | ASP.NET Core 10 / C# |
| **Frontend** | React + TypeScript |
| **ORM** | Entity Framework Core |
| **Databases** | PostgreSQL (production) & SQLite (local/dev) |
| **API** | REST + OpenAPI |
| **Architecture** | Modular Monolith |
| **Deployment** | Docker & Docker Compose |
| **Testing** | xUnit |

## Architecture Overview

OpenFlowErp is designed as a **Modular Monolith**:

- **Single Deployable Host**: All modules run within a single ASP.NET Core host process, simplifying development, debugging, transactions, and self-hosted deployment.
- **Strict Module Boundaries**: Each business domain (e.g., Inventory, Purchasing, Sales/CRM, Identity) lives in its own module with internal domain/data layers and a minimal public contract.
- **Decoupled Frontend**: The React + TypeScript administration dashboard communicates exclusively via documented REST + OpenAPI endpoints.
- **Database Flexibility**: Entity Framework Core supports both SQLite for zero-friction local development and PostgreSQL for production environments.

For full details, see the [Architecture Overview](docs/architecture/README.md) and [Architecture Decision Records](docs/decisions/README.md).

## Installation Vision

Once the core infrastructure and template packages are implemented, the intended getting-started experience will look like:

```bash
# Future vision (not yet available)
dotnet new install OpenFlowErp.Templates
dotnet new openerp -n MyCompany.Erp
cd MyCompany.Erp
docker compose up
```

Until Milestone 2 (Core Application Infrastructure) and Milestone 8 (Template Packaging) are completed, there are no installable packages or runnable templates.

## Roadmap

Development is organized into 10 milestones:

1. **Repository Foundation** *(Current)*
2. **Core Application Infrastructure**
3. **Authentication and Permissions**
4. **Dashboard**
5. **ERP Modules**
6. **CRM Modules**
7. **Docker and Local Deployment**
8. **Template Packaging**
9. **NuGet Publication**
10. **Visual Studio Integration**

See [ROADMAP.md](ROADMAP.md) for detailed milestone breakdowns.

## Contributing

Contributions, architectural feedback, and issue reports are welcome! Please read:

- [CONTRIBUTING.md](CONTRIBUTING.md) for guidelines on proposing changes and submitting pull requests.
- [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md) for community expectations.
- [SECURITY.md](SECURITY.md) for reporting security vulnerabilities.

## License

This project is licensed under the [MIT License](LICENSE) (subject to final maintainer approval).
