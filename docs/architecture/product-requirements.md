# Product Requirements Document (PRD) — OpenFlow ERP v1

## 1. Product Vision

**OpenFlow ERP** is an open-source, self-hosted, general-purpose Enterprise Resource Planning (ERP) system designed for small and medium businesses (SMBs). It provides an integrated operational and financial backbone—unifying inventory, purchasing, sales, and complete double-entry accounting—inside a single, auditable, Docker-deployable modular monolith.

OpenFlow ERP prioritizes **financial and inventory correctness**, **operational simplicity** (single-company per installation, Docker Compose deployment), and **clear module boundaries** so SMBs and contributors can adopt, audit, and extend the system without microservices complexity or proprietary lock-in.

## 2. Target Users & Personas

| Persona | Primary Responsibilities | Key Needs in OpenFlow ERP |
|---|---|---|
| **Business Owner / Managing Director** | Financial oversight, cash flow, margins, operational health | Accurate P&L, Balance Sheet, Trial Balance, AR/AP aging, reliable audit trail |
| **Accountant / Bookkeeper** | Chart of Accounts, journal entries, bank/cash payments, tax, period close | Strict double-entry enforcement, immutable posted entries, reversal workflows, period locks, subledger reconciliation |
| **Sales & Billing Clerk** | Customer management, quotes/orders, deliveries, invoicing, customer receipts | Fast order-to-cash flow, real-time stock visibility, automatic AR & revenue posting |
| **Purchasing & Receiving Clerk** | Supplier management, purchase orders, goods receipts, supplier bills & payments | Order-to-pay flow, 3-way match visibility (PO vs Receipt vs Bill), automatic AP & inventory posting |
| **Warehouse / Inventory Operator** | Warehouses, locations, stock receipts, issues, transfers, adjustments | Non-negative stock enforcement, movement ledger traceability, idempotent operations |
| **System Administrator** | User provisioning, RBAC roles, backups, upgrades, health monitoring | Fine-grained permission management, secure auth, health checks, documented backup/restore |

## 3. Business Problems Solved

1. **Disconnected Spreadsheets & Accounting**: Eliminates manual re-keying between stock spreadsheets, invoicing tools, and accounting software by posting financial entries atomically from operational events.
2. **Inventory Drift & Negative Stock**: Enforces append-only stock movement ledgers and concurrency-safe stock balances so physical and book quantities stay aligned.
3. **Opaque Financial History**: Prevents silent edits or deletions of posted financial records; all corrections require explicit, auditable reversal entries.
4. **High Self-Hosting Barrier**: Avoids complex Kubernetes/microservice topologies by shipping a single-command Docker Compose stack backed by PostgreSQL.

## 4. Core Workflows (v1)

### 4.1 Procure-to-Pay (P2P)
1. Create/select **Supplier** and **Purchase Order (PO)** with line items, quantities, unit costs, and tax codes.
2. Approve/confirm **Purchase Order**.
3. Record **Goods Receipt** against the PO -> **Inventory** receives stock (updates `StockBalance` & `StockMovement` + Moving Average Cost) and **Accounting** posts Goods Receipt accrual (`Dr Inventory Asset`, `Cr Goods Received Not Invoiced / Accrued AP`).
4. Record **Supplier Bill** against the PO/Receipt -> **Accounting** clears accrual, records tax input, and creates **Accounts Payable** (`Dr GRNI / Expense`, `Dr Input Tax`, `Cr Accounts Payable`).
5. Record **Vendor Payment** and allocate to Supplier Bill(s) -> **Accounting** posts `Dr Accounts Payable`, `Cr Cash/Bank`.

### 4.2 Order-to-Cash (O2C)
1. Create/select **Customer** and **Sales Order (SO)** with line items, unit prices, and tax codes.
2. Confirm **Sales Order** (validates customer/product/stock availability).
3. Record **Delivery / Shipment** against the SO -> **Inventory** issues stock and **Accounting** posts Cost of Goods Sold (`Dr COGS`, `Cr Inventory Asset`).
4. Issue **Customer Invoice** -> **Accounting** posts **Accounts Receivable**, revenue, and output tax (`Dr Accounts Receivable`, `Cr Sales Revenue`, `Cr Output Tax`).
5. Record **Customer Payment** and allocate to Invoice(s) -> **Accounting** posts `Dr Cash/Bank`, `Cr Accounts Receivable`.

### 4.3 Record-to-Report (R2R)
1. Configure **Chart of Accounts**, **Fiscal Year**, **Fiscal Periods**, **Tax Rates**, and **Currencies / Exchange Rates**.
2. Review automated subledger postings from Sales, Purchasing, and Inventory, plus manual **Journal Entries**.
3. Post adjustments or **Reversals** for erroneous posted entries.
4. Reconcile **AR/AP subledgers** and **Inventory valuation** to GL control accounts.
5. Generate **Trial Balance**, **General Ledger**, **Income Statement (P&L)**, **Balance Sheet**, and **AR/AP Aging** reports.
6. Execute **Period Close** (soft/hard lock) and **Year-End Close** (retained earnings transfer).

### 4.4 Initial Setup & Administration
1. Bootstrap first administrator account and company profile (**Organization**).
2. Configure base currency, fiscal calendar, default GL control accounts, warehouses, and roles/permissions.
3. Monitor system health, audit logs, and outbox/background job status.

## 5. Functional Requirements

| ID | Module | Requirement |
|---|---|---|
| FR-ID-01 | Identity | User authentication via email/password (JWT access + rotating refresh tokens), password reset, lockout after failed attempts. |
| FR-ID-02 | Identity | Role-Based Access Control (RBAC) with module-prefixed permissions (`module.resource.action`), role assignment, and security audit logging. |
| FR-ORG-01 | Organization | Single-company profile (legal name, tax ID, address, base currency ISO 4217, fiscal year start convention). |
| FR-ORG-02 | Organization | Configurable document numbering sequences (e.g., `SO-2026-0001`, `PO-...`, `INV-...`, `JE-...`). |
| FR-CAT-01 | Catalog | Product categories (hierarchical), Units of Measure (with decimal precision 0–6), and Products (SKU, name, type: Stockable/Service/Consumable, default tax category). |
| FR-INV-01 | Inventory | Warehouses and storage locations; opening stock, receive, issue, adjust, transfer, and transfer reversal operations. |
| FR-INV-02 | Inventory | Append-only `StockMovement` ledger, non-negative `StockBalance` enforcement, optimistic concurrency, and idempotency keys. |
| FR-INV-03 | Inventory | Moving Average Cost (MAC) valuation tracking per product/warehouse for stockable items. |
| FR-PUR-01 | Purchasing | Supplier master data, Purchase Orders (Draft -> Confirmed -> Partially Received/Received -> Closed/Cancelled). |
| FR-PUR-02 | Purchasing | Goods Receipts linked to POs and Inventory movements; Supplier Bills linked to POs/Receipts and Accounting AP. |
| FR-SAL-01 | Sales | Customer master data, Sales Orders (Draft -> Confirmed -> Partially Delivered/Delivered -> Closed/Cancelled). |
| FR-SAL-02 | Sales | Deliveries linked to SOs and Inventory movements; Customer Invoices linked to SOs/Deliveries and Accounting AR. |
| FR-ACC-01 | Accounting | Chart of Accounts (Asset, Liability, Equity, Revenue, Expense) with hierarchical parent/child accounts and control account flags. |
| FR-ACC-02 | Accounting | Fiscal Years and Fiscal Periods (`Open`, `SoftClosed`, `HardClosed`) with posting date validation. |
| FR-ACC-03 | Accounting | Manual & automated Journal Entries with strict `SUM(Debit) == SUM(Credit)` validation, immutable posted state, and reversal entries. |
| FR-ACC-04 | Accounting | AR & AP subledgers, Customer/Vendor Payments, partial/full payment allocations, and credit memos/refunds. |
| FR-ACC-05 | Accounting | Tax rates & rules (input/output tax accounts), base + foreign currency support with dated exchange rates and realized FX gain/loss. |
| FR-ACC-06 | Accounting | Financial reports: Trial Balance, General Ledger detail, Income Statement, Balance Sheet, AR/AP Aging. |
| FR-SYS-01 | System | System settings, cross-module operational diagnostics, outbox dead-letter inspection/retry, and health status. |

## 6. Non-Functional Requirements

- **NFR-01 (Correctness & Atomicity)**: Financial postings and stock balance updates must be ACID-compliant; balanced double-entry (`Debit == Credit`) is enforced in both domain logic and persistence checks.
- **NFR-02 (Idempotency)**: Mutating inventory and accounting posting endpoints/contracts must support idempotency keys to prevent duplicate movements or duplicate journal entries on retries.
- **NFR-03 (Auditability)**: Every financial posting, reversal, period close, stock movement, and security-sensitive action must record actor ID, UTC timestamp, and correlation/source reference.
- **NFR-04 (Performance)**: Standard list/ledger queries support server-side pagination; API p95 latency < 300ms for typical CRUD/posting operations under SMB workloads (10–100 concurrent users).
- **NFR-05 (Security)**: Fail-closed authorization on all business endpoints, PBKDF2 password hashing, short-lived JWTs, rate-limited auth endpoints, TLS-ready reverse proxy headers, no secrets in source control.
- **NFR-06 (Maintainability)**: Architecture tests in CI enforce module boundaries, `.Contracts`-only cross-module references, and `internal` persistence isolation.
- **NFR-07 (Deployability)**: Full stack (API, Frontend, PostgreSQL) starts cleanly via `docker compose up` with persistent volumes and documented backup/restore.

## 7. v1 Scope vs. Explicitly Excluded Features

### Included in v1
- Single-company installation.
- Identity & RBAC, Organization profile & numbering, Catalog, Inventory (multi-warehouse, MAC valuation), Purchasing (PO, Receipt, Bill), Sales (SO, Delivery, Invoice), Accounting (CoA, Fiscal Periods, GL, AR, AP, Payments, Taxes, Multi-currency FX, Core Reports, Period Close), System Management.
- English UI, REST JSON API + OpenAPI, Docker Compose deployment.

### Explicitly Excluded from v1
- Multi-company / multi-tenant consolidation or inter-company eliminations.
- Manufacturing / MRP / Bill of Materials (BOM) / Work Orders.
- Payroll & Human Resources (HRIS, leave, attendance).
- Point of Sale (POS) offline terminal sync.
- E-commerce storefront or customer/vendor self-service portals.
- Serial/lot/batch number tracking and FIFO/LIFO/Specific Identification costing (v1 uses Moving Average Cost).
- Automated bank feeds (Plaid/Open Banking) — manual bank/cash payment recording only in v1.
- Microservices, distributed message brokers (Kafka/RabbitMQ), or multi-region active-active clustering.

## 8. Acceptance Criteria (v1 Release Gate)

1. All 8 modules compile, pass architecture boundary tests (`DependencyRulesTests`, `EndpointAuthorizationTests`, `ModuleCoverageTests`), and run against PostgreSQL 17+.
2. End-to-end **Procure-to-Pay** and **Order-to-Cash** workflows execute cleanly through UI and API, producing balanced GL entries and reconciled AR/AP/Inventory subledgers.
3. Attempting to post an unbalanced journal entry, post into a closed fiscal period, or drive stock negative fails deterministically with clear domain errors.
4. Concurrent stock updates and idempotent retries pass without lost updates or duplicate ledger entries.
5. `docker compose up` brings up PostgreSQL, API, and Frontend with passing `/health/live` and `/health/ready` checks, and documented backup/restore procedures succeed on a clean volume.
