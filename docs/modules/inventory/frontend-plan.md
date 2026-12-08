# Inventory Module — Planned React + TypeScript Frontend Screens

> **Status:** Planned (Phase 6 design only; UI implementation is deferred to the Frontend milestone).

Aligned with [ADR-0003](../../decisions/0003-react-vs-blazor.md), the React + TypeScript SPA will consume the `/api/inventory/*` REST + OpenAPI endpoints via generated TypeScript clients.

| Screen | Route | Primary API Endpoints | Key Capabilities |
| --- | --- | --- | --- |
| **Inventory Dashboard** | `/inventory` | `GET /api/inventory/stock`, `GET /api/inventory/movements` | Stock summary KPIs, zero/low-stock alerts, recent movements feed |
| **Products** | `/inventory/products` | `GET/POST/PUT/DELETE /api/inventory/products` | Searchable paginated table, category/active filters, create/edit modal, deactivate action |
| **Categories** | `/inventory/categories` | `GET/POST/PUT/DELETE /api/inventory/categories` | Hierarchical category list/tree, parent selection, deactivate action |
| **Units of Measure** | `/inventory/units` | `GET/POST/PUT/DELETE /api/inventory/units` | Abbreviation & decimal precision (`0..6`) management |
| **Warehouses** | `/inventory/warehouses` | `GET/POST/PUT/DELETE /api/inventory/warehouses` | Warehouse directory, code/address management, deactivate action |
| **Storage Locations** | `/inventory/warehouses/:id/locations` | `GET/POST/PUT/DELETE /api/inventory/warehouses/{id}/locations` | Nested bin/aisle hierarchy per warehouse |
| **Stock Overview** | `/inventory/stock` | `GET /api/inventory/stock`, `GET /api/inventory/stock/{productId}` | On-hand balances by product, warehouse, and storage location |
| **Stock Movements** | `/inventory/movements` | `GET /api/inventory/movements` | Read-only filterable audit ledger (type, date range, product, warehouse) |
| **Receipts** | `/inventory/operations/receipts` | `POST /api/inventory/receipts`, `POST /api/inventory/opening-stock` | Receive stock or record opening balances with client-generated `Idempotency-Key` |
| **Issues** | `/inventory/operations/issues` | `POST /api/inventory/issues` | Issue stock with live available-balance check and UoM precision input validation |
| **Transfers** | `/inventory/operations/transfers` | `POST /api/inventory/transfers`, `POST /api/inventory/transfers/{id}/reverse` | Atomic source-to-destination transfer form and transfer reversal action |
