# Inventory Module — REST API Specification

All `/api/inventory/*` endpoints require a valid **JWT Bearer** token (`401 Unauthorized` when missing/invalid) and the corresponding module permission (`403 Forbidden` when missing). See [Security & Deployment Hardening](../../security/README.md).

## Endpoint-to-Permission Mapping

| Resource | Endpoints | Required Permission |
| --- | --- | --- |
| **Products (Read)** | `GET /api/inventory/products`, `GET /api/inventory/products/{id}` | `inventory.products.read` |
| **Products (Write)** | `POST /api/inventory/products`, `PUT /api/inventory/products/{id}`, `DELETE /api/inventory/products/{id}` | `inventory.products.manage` |
| **Categories (Read)** | `GET /api/inventory/categories`, `GET /api/inventory/categories/{id}` | `inventory.categories.read` |
| **Categories (Write)** | `POST /api/inventory/categories`, `PUT /api/inventory/categories/{id}`, `DELETE /api/inventory/categories/{id}` | `inventory.categories.manage` |
| **Units (Read)** | `GET /api/inventory/units`, `GET /api/inventory/units/{id}` | `inventory.units.read` |
| **Units (Write)** | `POST /api/inventory/units`, `PUT /api/inventory/units/{id}`, `DELETE /api/inventory/units/{id}` | `inventory.units.manage` |
| **Warehouses & Locations (Read)** | `GET /api/inventory/warehouses`, `GET /api/inventory/warehouses/{id}`, `GET /api/inventory/warehouses/{warehouseId}/locations`, `GET /api/inventory/locations/{id}` | `inventory.warehouses.read` |
| **Warehouses & Locations (Write)** | `POST/PUT/DELETE` on `/warehouses`, `/warehouses/{warehouseId}/locations`, `/locations/{id}` | `inventory.warehouses.manage` |
| **Stock & Movements (Read)** | `GET /api/inventory/stock`, `GET /api/inventory/stock/{productId}`, `GET /api/inventory/stock/reconciliation`, `GET /api/inventory/movements` | `inventory.stock.read` |
| **Opening Stock** | `POST /api/inventory/opening-stock` | `inventory.stock.open` |
| **Stock Receipt** | `POST /api/inventory/receipts` | `inventory.stock.receive` |
| **Stock Issue** | `POST /api/inventory/issues` | `inventory.stock.issue` |
| **Stock Adjustment** | `POST /api/inventory/adjustments` | `inventory.stock.adjust` |
| **Stock Transfer** | `POST /api/inventory/transfers` | `inventory.stock.transfer` |
| **Transfer Reversal** | `POST /api/inventory/transfers/{transferGroupId}/reverse` | `inventory.stock.reverse` |

Base path: `/api/inventory`

All errors return RFC 7807 `ProblemDetails`. List endpoints support `page` (1-based, default `1`) and `pageSize` (default `20`, max `100`).

## 1. Products
- `GET /api/inventory/products?search=&categoryId=&isActive=&page=1&pageSize=20`
- `GET /api/inventory/products/{id}`
- `POST /api/inventory/products` — creates product (`201 Created`)
- `PUT /api/inventory/products/{id}` — updates product (`200 OK`)
- `DELETE /api/inventory/products/{id}` — deactivates product (`IsActive = false`, `200 OK` or `204 No Content`)

## 2. Categories
- `GET /api/inventory/categories?isActive=&page=1&pageSize=20`
- `GET /api/inventory/categories/{id}`
- `POST /api/inventory/categories`
- `PUT /api/inventory/categories/{id}`
- `DELETE /api/inventory/categories/{id}` (deactivates category)

## 3. Units of Measure
- `GET /api/inventory/units?isActive=&page=1&pageSize=20`
- `GET /api/inventory/units/{id}`
- `POST /api/inventory/units`
- `PUT /api/inventory/units/{id}`
- `DELETE /api/inventory/units/{id}` (deactivates unit)

## 4. Warehouses & Storage Locations
- `GET /api/inventory/warehouses?isActive=&page=1&pageSize=20`
- `GET /api/inventory/warehouses/{id}`
- `POST /api/inventory/warehouses`
- `PUT /api/inventory/warehouses/{id}`
- `DELETE /api/inventory/warehouses/{id}` (deactivates warehouse)
- `GET /api/inventory/warehouses/{warehouseId}/locations?isActive=&page=1&pageSize=20`
- `GET /api/inventory/locations/{id}`
- `POST /api/inventory/warehouses/{warehouseId}/locations`
- `PUT /api/inventory/locations/{id}`
- `DELETE /api/inventory/locations/{id}` (deactivates location)

## 5. Stock Queries & Operations
All stock-changing `POST` endpoints require the `Idempotency-Key` HTTP header (or `idempotencyKey` body field).

- `GET /api/inventory/stock?productId=&warehouseId=&locationId=&page=1&pageSize=20`
- `GET /api/inventory/stock/{productId}` — total on-hand plus per-warehouse/location breakdown
- `POST /api/inventory/opening-stock` — records `OpeningBalance`
- `POST /api/inventory/receipts` — records `Receipt`
- `POST /api/inventory/issues` — records `Issue`
- `POST /api/inventory/adjustments` — records `AdjustmentIn` or `AdjustmentOut`
- `POST /api/inventory/transfers` — atomic `TransferOut` + `TransferIn`
- `POST /api/inventory/transfers/{transferGroupId}/reverse` — atomic compensating transfer reversal
- `GET /api/inventory/movements?productId=&warehouseId=&locationId=&movementType=&fromUtc=&toUtc=&page=1&pageSize=20`
