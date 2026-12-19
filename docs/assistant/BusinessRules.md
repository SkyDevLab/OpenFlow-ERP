# OpenFlow ERP — Business Rules Reference for AI Assistant

This document captures the authoritative domain and financial rules enforced by OpenFlow ERP so the AI Assistant interprets metrics, statuses, and anomalies accurately.

---

## 1. Accounting & Financial Integrity
- **Double-Entry Accounting**: Every `JournalEntry` must balance (`SUM(DebitAmount) == SUM(CreditAmount)`) before posting.
- **Immutable Posted Ledger**: Once a `JournalEntry` reaches `Posted` status, it cannot be edited or deleted. Corrections are made only via an offsetting reversal entry (`Reversed`).
- **Fiscal Period Enforcement**: Financial postings (`JournalEntry`, `PurchaseBill`, `SalesInvoice`, `SupplierPayment`, `CustomerPayment`) require the target `EntryDate` to fall within an `Open` `FiscalPeriod`.
- **Standard Control Accounts**:
  - `1010` Cash, `1020` Bank
  - `1200` Accounts Receivable (AR) Control
  - `1500` Input Tax, `2200` Output Tax
  - `2100` Accounts Payable (AP) Control
  - `3100` Retained Earnings
  - `4100` Sales Revenue, `5100` Purchases & Operating Expenses

---

## 2. Inventory & Costing
- **Moving Average Cost (MAC)**: Inventory is valued using perpetual Moving Average Cost per `(ProductId, WarehouseId)`. Receipts recalculate `AverageUnitCost = (PreviousValue + ReceiptCost) / NewQuantityOnHand`.
- **Non-Negative Stock**: Issues and transfers out cannot reduce `QuantityOnHand` below `0` (or `AvailableQuantity = QuantityOnHand - QuantityReserved`).
- **Low Stock / Reorder Threshold**: A product is considered low stock when its `QuantityOnHand` is at or below its `Product.ReorderLevel` (or `<= 0` for out-of-stock).
- **Immutable Stock Ledger**: `StockMovements` are append-only; corrections are recorded as `Adjustment` or `Reversal` movements.

---

## 3. Purchasing (Purchase-to-Pay)
- **Lifecycle**: `Supplier` -> `PurchaseOrder` (`Draft` -> `Submitted` -> `Received`) -> `GoodsReceipt` (increases inventory) -> `PurchaseBill` (`Draft` -> `Submitted` -> `Posted` -> `Paid`) -> `SupplierPayment`.
- **Accounts Payable (AP)**: Outstanding payables equal the sum of `BalanceDue` (`TotalAmount - AmountPaid`) on `Posted` or `PartiallyPaid` `PurchaseBills`.
- **Overdue Payables**: Posted/partially paid `PurchaseBills` where `BalanceDue > 0` and `DueDate < TodayUtc`.

---

## 4. Sales (Order-to-Cash)
- **Lifecycle**: `Customer` -> `SalesQuotation` (optional) -> `SalesOrder` (`Draft` -> `Confirmed` -> `Delivered` -> `Invoiced`) -> `SalesDeliveryNote` (issues inventory) -> `SalesInvoice` (`Draft` -> `Submitted` -> `Posted` -> `Paid`) -> `CustomerPayment`.
- **Accounts Receivable (AR)**: Outstanding receivables equal the sum of `BalanceDue` (`TotalAmount - AmountPaid`) on `Posted` or `PartiallyPaid` `SalesInvoices`.
- **Overdue Receivables**: Posted/partially paid `SalesInvoices` where `BalanceDue > 0` and `DueDate < TodayUtc`.
- **Revenue Recognition**: Recognized revenue is derived from `Posted`/`PartiallyPaid`/`Paid` `SalesInvoices` (excluding `Draft` and `Void`).

---

## 5. Security & Multi-Module Isolation
- **Permission-Based Access Control (PBAC)**: Every endpoint and Assistant intent is gated by a granular `<module>.<resource>.<action>` permission code.
- **No Cross-Module Direct DB Access**: Modules communicate exclusively via `*.Contracts` interfaces or integration events.
