# Module Boundaries & Dependency Rules

## 1. Module Catalog (8 Modules)

OpenFlow ERP is organized into 8 cohesive business modules plus `Core`, `Infrastructure`, and `Api`.

| Module | Assembly Name | PostgreSQL Schema | Primary Responsibilities |
|---|---|---|---|
| **Identity** | `OpenFlowErp.Modules.Identity` | `identity` | Users, roles, permissions, JWT/refresh tokens, password policy, lockout, security audit log |
| **Organization** | `OpenFlowErp.Modules.Organization` | `organization` | Single-company profile, legal/tax identity, base currency code, fiscal calendar defaults, document numbering sequences |
| **Catalog** | `OpenFlowErp.Modules.Catalog` | `catalog` | Products (SKU, type: Stockable/Service/Consumable), product categories, units of measure & precision, default tax categories |
| **Inventory** | `OpenFlowErp.Modules.Inventory` | `inventory` | Warehouses, storage locations, stock balances, append-only stock movements, Moving Average Cost (MAC) valuation, stock idempotency |
| **Purchasing** | `OpenFlowErp.Modules.Purchasing` | `purchasing` | Suppliers, Purchase Orders (PO), Goods Receipts, Supplier Bills (AP invoices) |
| **Sales** | `OpenFlowErp.Modules.Sales` | `sales` | Customers, Sales Orders (SO), Deliveries/Shipments, Customer Invoices (AR invoices) |
| **Accounting** | `OpenFlowErp.Modules.Accounting` | `accounting` | Chart of Accounts, fiscal years/periods, journal entries & lines, GL, AR/AP subledgers, payments & allocations, tax rates, currencies & FX rates, financial reports, period close |
| **System Management** | `OpenFlowErp.Modules.System` | `system` | System settings, cross-module outbox diagnostics & dead-letter retry, operational audit/health views |

## 2. Dependency Rules (Enforced by Architecture Tests)

Following `OpenERPBuilderKit`'s `DependencyRulesTests`:

1. **`OpenFlowErp.Core`**: Zero references to `Infrastructure`, `Api`, `Modules.*`, `EntityFrameworkCore`, `AspNetCore`, or `Npgsql`.
2. **`OpenFlowErp.Infrastructure`**: References `Core` only (plus framework packages). Never references `Api` or any `Modules.*`.
3. **Pure `.Contracts` Assemblies**: Every module that exposes services or events to other modules has a separate `OpenFlowErp.Modules.<Name>.Contracts` assembly.
   - `.Contracts` assemblies may reference `Core` and other `.Contracts` assemblies only.
   - `.Contracts` assemblies **must not** reference `EntityFrameworkCore`, `Infrastructure`, `Api`, or any module implementation assembly.
4. **Module Implementation Assemblies**:
   - May reference `Core`, `Infrastructure`, their own `.Contracts`, and other modules' `.Contracts` assemblies **only**.
   - **Never** reference another module's implementation assembly (`OpenFlowErp.Modules.<Other>`).
   - **Never** reference `OpenFlowErp.Api`.
5. **Persistence Isolation**:
   - Every `DbContext` (`*DbContext`) and `IEntityTypeConfiguration<T>` must be `internal`.
   - Every `DbContext` must inherit from `ModuleDbContext`, which enforces at model-build time that all mapped entity types belong to the module's own assembly (or `Core`).
6. **`OpenFlowErp.Api`**:
   - References all module implementation assemblies solely to register them via `AddModule<TModule>(configuration)` in `Program.cs`. Contains no business logic.

## 3. Allowed Dependency Matrix (DAG)

| Module | Allowed `.Contracts` Dependencies | Forbidden Dependencies |
|---|---|---|
| **Identity** | *(none)* | All other modules |
| **Organization** | *(none)* | All other modules |
| **Catalog** | `Organization.Contracts` (optional) | `Inventory`, `Purchasing`, `Sales`, `Accounting`, `Identity`, `System` |
| **Accounting** | `Organization.Contracts` | `Sales`, `Purchasing`, `Inventory`, `Catalog`, `Identity`, `System` |
| **Inventory** | `Catalog.Contracts`, `Organization.Contracts` | `Sales`, `Purchasing`, `Accounting`, `Identity`, `System` |
| **Purchasing** | `Organization.Contracts`, `Catalog.Contracts`, `Inventory.Contracts`, `Accounting.Contracts` | `Sales`, `Identity`, `System` |
| **Sales** | `Organization.Contracts`, `Catalog.Contracts`, `Inventory.Contracts`, `Accounting.Contracts` | `Purchasing`, `Identity`, `System` |
| **System** | `Organization.Contracts`, `Identity.Contracts`, `Accounting.Contracts` | Direct writes to other modules' tables |

> [!NOTE]
> Notice that **Accounting** has **zero** dependencies on `Sales`, `Purchasing`, or `Inventory`. Operational modules push postings into `Accounting` via `Accounting.Contracts`, keeping the dependency graph a strict Directed Acyclic Graph (DAG).

## 4. Module Boundary Diagram

```mermaid
flowchart LR
    subgraph Layer0["Foundation"]
        Org["Organization"]
        Id["Identity"]
    end

    subgraph Layer1["Master & Ledger Core"]
        Cat["Catalog"]
        Acc["Accounting"]
    end

    subgraph Layer2["Stock"]
        Inv["Inventory"]
    end

    subgraph Layer3["Operational Flows"]
        Pur["Purchasing"]
        Sal["Sales"]
    end

    subgraph Layer4["Operations"]
        Sys["System Management"]
    end

    Acc -->|"Organization.Contracts"| Org
    Inv -->|"Catalog.Contracts"| Cat
    Inv -->|"Organization.Contracts"| Org
    Pur -->|"Organization/Catalog/Inventory/Accounting .Contracts"| Inv
    Pur --> Acc
    Sal -->|"Organization/Catalog/Inventory/Accounting .Contracts"| Inv
    Sal --> Acc
    Sys -->|"Identity/Organization/Accounting .Contracts"| Id
    Sys --> Acc
```

## 5. Permission Namespace Ownership

Each module implements `IPermissionProvider` and owns permissions prefixed with its `ModuleName`:
- `identity.*`
- `organization.*`
- `catalog.*`
- `inventory.*`
- `purchasing.*`
- `sales.*`
- `accounting.*`
- `system.*`

`EndpointAuthorizationTests` will be extended in Phase 1 to assert that every `/api/<module>/*` endpoint (except explicit `[AllowAnonymous]` auth endpoints like `/api/identity/login`) requires a `Permission:*` authorization policy.
