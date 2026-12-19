# OpenFlow ERP AI Assistant — Supported Intents Catalog

This document defines the canonical intents, required permissions, synonyms, allowed filters, and allowed groupings supported by the OpenFlow ERP AI Assistant.

---

## 1. Inventory (`inventory`)

| IntentId | Required Permission | Description | Allowed Filters | Allowed GroupBy |
|---|---|---|---|---|
| `stock_summary` | `inventory.stock.read` | Total stock quantity and valuation across warehouses | `warehouse`, `warehouseId`, `product`, `sku`, `category` | `warehouse`, `category`, `product` |
| `low_stock` | `inventory.stock.read` | Products at or below reorder level or out of stock | `warehouse`, `warehouseId`, `category`, `threshold` | `warehouse`, `category` |
| `stock_movements` | `inventory.stock.read` | Recent stock receipts, issues, transfers, and adjustments | `warehouse`, `product`, `sku`, `movementType` | `movementType`, `warehouse` |
| `warehouse_list` | `inventory.warehouses.read` | Active warehouses and storage location counts | `isActive`, `code` | — |

**Common Synonyms**: `stock`, `inventory`, `inventroy` (typo), `on hand`, `warehouse`, `reorder`, `low stock`, `out of stock`, `valuation`.

---

## 2. Sales (`sales`)

| IntentId | Required Permission | Description | Allowed Filters | Allowed GroupBy |
|---|---|---|---|---|
| `sales_summary` | `sales.invoices.read` | Total invoiced sales revenue, invoice count, and averages for a period | `customer`, `customerId`, `status` | `customer`, `status`, `month` |
| `open_orders` | `sales.orders.read` | Confirmed or pending sales orders awaiting delivery/invoicing | `customer`, `status` | `customer`, `status` |
| `receivables_summary` | `sales.invoices.read` | Outstanding & overdue Accounts Receivable (AR) balances | `customer`, `overdueOnly`, `status` | `customer` |
| `top_customers` | `sales.customers.read` | Top customers ranked by invoiced revenue | `isActive` | `customer` |

**Common Synonyms**: `sales`, `revenue`, `invoices`, `receivables`, `recievables` (typo), `ar`, `customers`, `orders`, `overdue`.

---

## 3. Purchasing (`purchasing`)

| IntentId | Required Permission | Description | Allowed Filters | Allowed GroupBy |
|---|---|---|---|---|
| `purchasing_summary` | `purchasing.bills.read` | Total purchase bills and spend for a period | `supplier`, `supplierId`, `status` | `supplier`, `status`, `month` |
| `open_purchase_orders` | `purchasing.orders.read` | Submitted or partially received purchase orders | `supplier`, `status` | `supplier`, `status` |
| `payables_summary` | `purchasing.bills.read` | Outstanding & overdue Accounts Payable (AP) balances | `supplier`, `overdueOnly`, `status` | `supplier` |
| `top_suppliers` | `purchasing.suppliers.read` | Top suppliers ranked by billed spend | `isActive` | `supplier` |

**Common Synonyms**: `purchasing`, `procurement`, `payables`, `ap`, `bills`, `vendors`, `suppliers`, `po`, `purchase orders`.

---

## 4. Accounting (`accounting`)

| IntentId | Required Permission | Description | Allowed Filters | Allowed GroupBy |
|---|---|---|---|---|
| `trial_balance_summary` | `accounting.accounts.read` | Account balances grouped by account type (`Asset`, `Liability`, `Equity`, `Revenue`, `Expense`) | `accountType`, `accountCode` | `accountType` |
| `journal_entries` | `accounting.journals.read` | Recent posted/draft journal entries and debit/credit totals | `status`, `sourceModule`, `accountCode` | `status`, `sourceModule` |
| `cash_position` | `accounting.accounts.read` | Current balance of Cash (`1010`) and Bank (`1020`) accounts | `accountCode` | `account` |

**Common Synonyms**: `accounting`, `ledger`, `gl`, `trial balance`, `journal`, `cash`, `bank`, `balance`, `debts`, `assets`.

---

## 5. Catalog (`catalog`)

| IntentId | Required Permission | Description | Allowed Filters | Allowed GroupBy |
|---|---|---|---|---|
| `product_lookup` | `catalog.products.read` | Search products by SKU, name, or category | `sku`, `name`, `category`, `isActive` | `category` |

**Common Synonyms**: `catalog`, `products`, `items`, `sku`, `categories`.

---

## 6. Supported Date & Period Expressions
Lite and Smart modes normalize relative time expressions against `AssistantContext.TodayUtc`:
- `today`, `yesterday`
- `this week`, `last week`
- `this month`, `last month`
- `this quarter`, `last quarter`
- `this year`, `last year`
- `last N days` / `N days` (e.g., `last 30 days`, `90 days`)
