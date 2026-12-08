# ADR-0006: Inventory Costing & Valuation Method (Moving Average Cost)

- **Status**: Accepted
- **Date**: 2026-12-06

## Context
Perpetual inventory accounting requires assigning a unit cost to outgoing stock issues (COGS) and maintaining total inventory asset value reconciled to the General Ledger.

## Alternatives Considered
1. **FIFO / LIFO Cost Layers**: Requires complex per-receipt cost-layer consumption queues, backdated cost recalculation chains, and lot tracking (explicitly out of v1 scope).
2. **Standard Costing with Variance Accounts**: Requires manufacturing/variance configuration overhead not suited for general SMBs in v1.
3. **Moving Average Cost (MAC / Weighted Average)**: Recalculates `AverageUnitCost = (ExistingValue + ReceiptValue) / (ExistingQty + ReceiptQty)` on receipts and issues at current `AverageUnitCost`.

## Decision
Use **Moving Average Cost (MAC)** per `(Product, Warehouse, StorageLocation?)` for v1 perpetual inventory valuation, modeled as a dedicated `InventoryValuationAccount` aggregate + append-only `InventoryValuationEntry` ledger inside the `Inventory` module (`inventory` schema), separate from `StockBalance` (see [inventory-valuation.md](../inventory-valuation.md)).

## Consequences
- **Positive**: Simple, deterministic, O(1) cost lookup on stock issue, naturally reconciles `StockBalance.TotalValue` to GL `Inventory Asset`.
- **Negative**: Backdated receipts or negative-stock overrides cannot be supported cleanly without cost-layer replay; v1 enforces non-negative stock and chronological posting.
