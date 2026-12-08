# ADR-0005: Double-Entry Accounting & Immutable Ledger

- **Status**: Accepted
- **Date**: 2026-12-06

## Context
OpenFlow ERP must provide complete double-entry accounting suitable for SMB financial reporting and auditability.

## Alternatives Considered
1. **Mutable journal entries (edit/delete posted entries)**: Unacceptable for accounting integrity and audit compliance.
2. **Single-entry or simplified cashbook**: Fails product requirement for complete double-entry accounting.
3. **Strict double-entry GL with immutable posted entries and compensating reversals**: Enforces `SUM(DebitBase) == SUM(CreditBase)`, control account protection, and fiscal period locks.

## Decision
Implement a complete double-entry General Ledger where `Posted` `JournalEntry` and `JournalLine` records are immutable, all corrections use explicit reversal entries, and operational modules post via `IAccountingPostingService` with idempotency keys.

## Consequences
- **Positive**: Complete audit trail, guaranteed Trial Balance equilibrium, deterministic AR/AP/Inventory-to-GL reconciliation.
- **Negative**: Users cannot "quick-edit" a posted invoice or journal entry; UI must provide a frictionless "Reverse / Credit" workflow.
