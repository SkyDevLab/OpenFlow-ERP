# Accounting Architecture — OpenFlow ERP

Accounting is a **first-class, double-entry financial core**. Operational modules (`Sales`, `Purchasing`, `Inventory`) never write to accounting tables directly; they invoke `OpenFlowErp.Modules.Accounting.Contracts` (`IAccountingPostingService`, `IFiscalCalendarService`, `ITaxCalculationService`).

## 1. Chart of Accounts (CoA) & Account Hierarchies

- **Account Types & Normal Balances**:
  - `Asset` (Normal: `Debit`)
  - `Liability` (Normal: `Credit`)
  - `Equity` (Normal: `Credit`)
  - `Revenue` (Normal: `Credit`)
  - `Expense` (Normal: `Debit`, includes COGS)
- **Hierarchy**: Self-referencing `ParentAccountId` allows grouping (e.g., `1000 Assets` -> `1100 Current Assets` -> `1110 Cash & Bank`).
  - **Posting vs. Header Accounts**: Only accounts with `IsPostingAllowed = true` (leaf accounts) can appear on `JournalLine`s. Header/summary accounts aggregate child balances in reports.
  - **Control Accounts**: `IsControlAccount = true` marks AR (`1200`), AP (`2100`), Inventory (`1300`), and GRNI (`2150`). Manual journal entries to control accounts are blocked (or restricted by elevated permission) to preserve subledger-to-GL reconciliation.
- **Default CoA Seeding**: On initial organization setup, a standard SMB Chart of Accounts template is seeded (configurable before first posting).

## 2. Fiscal Years & Periods

- A **FiscalYear** defines a non-overlapping date range (e.g., `2026-01-01` to `2026-12-31`) divided into **FiscalPeriods** (12 monthly periods + optional Period 13 for year-end adjustments).
- **Period Statuses**:
  - `Open`: Normal operational and manual postings allowed.
  - `SoftClosed`: Operational subledger postings (`Sales`, `Purchasing`, `Inventory`) are blocked; manual adjustment entries allowed with `accounting.periods.post_soft_closed` permission.
  - `HardClosed`: No postings or reversals allowed into this period.
- **Validation**: Every `PostJournalEntry` call resolves the `FiscalPeriod` matching `PostingDate` and rejects the transaction if no `Open` (or authorized `SoftClosed`) period exists.

## 3. Journal Entries, Debit/Credit Validation, Posting & Reversal

- **Double-Entry Invariant**:
  - Every `JournalLine` has `DebitBase >= 0`, `CreditBase >= 0`, and strictly one of `DebitBase > 0` or `CreditBase > 0` (never both > 0, never both 0).
  - A `JournalEntry` can transition from `Draft` to `Posted` **only** if:
    1. It has at least 2 lines.
    2. `SUM(DebitBase) == SUM(CreditBase)` (exact equality in base currency).
    3. Every referenced `AccountId` exists, is active, and has `IsPostingAllowed == true`.
    4. `PostingDate` falls in an `Open` (or authorized `SoftClosed`) `FiscalPeriod`.
- **Immutability & Reversal**:
  - Once `Posted`, `JournalEntry` and `JournalLine` rows are **immutable**.
  - Corrections require **Reversal**: creates a new `JournalEntry` with swapped Debits and Credits, sets `ReversalOfEntryId = original.Id`, marks `original.Status = Reversed` and `original.ReversedByEntryId = reversal.Id`.
  - If the original period is `HardClosed`, the reversal is posted in the next `Open` period with an explicit `PostingDate`.

## 4. General Ledger (GL), AR, AP, and Payments

- **General Ledger**: Derived directly from `Posted` (and `Reversed`, which remain in GL alongside their reversing entry) `JournalLine`s. There is no separate mutable GL balance table that can drift from `JournalLine`s (or if materialized views/caches are used later, they are strictly derived).
- **Accounts Receivable (AR) Subledger**:
  - Posting a `CustomerInvoice` creates a `JournalEntry` (`Dr AR Control`, `Cr Revenue`, `Cr Output Tax`) **and** a `ReceivableItem` (`OriginalAmount`, `OpenAmount`, `DueDate`, `CustomerId`) atomically inside `AccountingDbContext`.
  - Posting an inbound `Payment` creates a `JournalEntry` (`Dr Cash/Bank`, `Cr AR Control`) and `PaymentAllocation` rows that decrement `ReceivableItem.OpenAmount` (with optimistic concurrency `Version` check so over-allocation is impossible).
- **Accounts Payable (AP) Subledger**:
  - Posting a `SupplierBill` creates a `JournalEntry` (`Dr GRNI or Expense`, `Dr Input Tax`, `Cr AP Control`) **and** a `PayableItem`.
  - Posting an outbound `Payment` creates a `JournalEntry` (`Dr AP Control`, `Cr Cash/Bank`) and `PaymentAllocation` rows that decrement `PayableItem.OpenAmount`.

## 5. Tax Configuration, Currency & Exchange Rates

- **Tax Configuration**:
  - `TaxRate` defines percentage, applicability (`Sales`, `Purchase`, `Both`), `OutputTaxAccountId`, and `InputTaxAccountId`.
  - Document lines support **multiple tax components per line** (e.g., federal + state, or CGST + SGST); `Accounting` computes/validates each component and posts tax amounts to the respective configured GL accounts.
- **Currency & Exchange Rates**:
  - Every installation has one **Base Currency** (from `Organization`).
  - Transactions in foreign currency store `CurrencyCode`, `ExchangeRate` (at transaction date), `AmountForeign`, and `AmountBase = Round(AmountForeign * ExchangeRate, baseDecimals)`.
  - `JournalEntry` balancing (`SUM(DebitBase) == SUM(CreditBase)`) is always enforced in **Base Currency**.
  - **Realized FX Gain/Loss**: When a foreign-currency `Payment` settles a `ReceivableItem` or `PayableItem` at a different exchange rate than the invoice/bill, `Accounting` automatically posts the difference to the configured `Realized FX Gain` or `Realized FX Loss` account so the AR/AP control account reconciles to zero in base currency.

## 6. Financial Reporting & Period Closing

- **Core Reports (v1)**:
  1. **Trial Balance**: Opening balance + Period Debits/Credits + Ending balance per account for a date/period range.
  2. **General Ledger Detail**: Chronological `JournalLine`s per account with running balance and source document links.
  3. **Income Statement (P&L)**: `Revenue - Expense` for a date/period range.
  4. **Balance Sheet**: `Asset = Liability + Equity + Net Income (Current Year)` as of a given date.
  5. **AR / AP Aging**: Open `ReceivableItem` / `PayableItem` bucketed by `Current`, `1–30`, `31–60`, `61–90`, `90+` days past due.
- **Period Closing & Year-End Close**:
  - **Period Close**: Verifies no unposted/failed outbox postings target the period, transitions `FiscalPeriod` `Open` -> `SoftClosed` -> `HardClosed`, logs `AccountingAuditLog`.
  - **Year-End Close**: Computes net income (`Revenue - Expense`) for the closing `FiscalYear` and generates a closing `JournalEntry` in Period 13 (or last day of fiscal year) zeroing Revenue/Expense accounts into `Retained Earnings` (`Equity`).

## 7. Cross-Module Integration: Sales, Purchasing & Inventory -> Accounting

| Trigger Event | Source Module | Accounting Journal Entry |
|---|---|---|
| **Goods Receipt Posted** (Stockable item) | Purchasing | `Dr Inventory Asset` / `Cr GRNI (Accrued AP)` |
| **Supplier Bill Posted** (against Receipt) | Purchasing | `Dr GRNI`, `Dr Input Tax` / `Cr AP Control` |
| **Supplier Bill Posted** (Service/Expense) | Purchasing | `Dr Expense`, `Dr Input Tax` / `Cr AP Control` |
| **Delivery / Shipment Posted** | Sales | `Dr COGS` / `Cr Inventory Asset` (at Moving Average Cost) |
| **Customer Invoice Posted** | Sales | `Dr AR Control` / `Cr Sales Revenue`, `Cr Output Tax` |
| **Stock Adjustment (+ / -)** | Inventory | `Dr/Cr Inventory Asset` / `Cr/Dr Inventory Adjustment (Shrinkage/Gain)` |
| **Customer / Vendor Payment Posted** | Accounting | `Dr Cash/Bank` / `Cr AR Control` (or `Dr AP Control` / `Cr Cash/Bank` + FX Gain/Loss) |

## 8. Atomicity, Idempotency, Failures, Retries & Reconciliation

- **Atomicity**: Operational state transitions that create financial impact (e.g., `CustomerInvoice.Post`, `GoodsReceipt.Post`, `DeliveryNote.Post`) execute inside a **shared PostgreSQL transaction** (`IModuleTransactionCoordinator`) spanning the operational `DbContext`, `InventoryDbContext` (if stock moves), and `AccountingDbContext`. Either all commit together, or all roll back.
- **Idempotency**: Every `IAccountingPostingService.PostAsync(PostJournalRequest)` requires a deterministic `IdempotencyKey` (e.g., `sales:invoice:{InvoiceId}:post`). `AccountingDbContext` persists `AccountingPostingIdempotency` with a unique index on `IdempotencyKey` and `RequestHash`. Duplicate calls with the same key and hash return the existing `JournalEntryId`; conflicting payloads return `409 Conflict`.
- **Posting Failures & Retries**:
  - Synchronous domain/validation failures (closed period, inactive account, insufficient stock) immediately roll back the shared transaction and return `422 Unprocessable Entity` / `409 Conflict` to the caller.
  - Transient DB failures (serialization/concurrency conflicts) are retried by the application service with bounded exponential backoff.
  - Asynchronous side-effect notifications use the **Transactional Outbox** with retry + dead-lettering (`System` module diagnostics).
- **Reconciliation**:
  - `Accounting` provides automated **Reconciliation Checks** comparing:
    1. `SUM(ReceivableItem.OpenAmountBase)` == GL balance of `AR Control` account.
    2. `SUM(PayableItem.OpenAmountBase)` == GL balance of `AP Control` account.
    3. `Inventory.Contracts` total stock valuation == GL balance of `Inventory Asset` account.
  - Any discrepancy is surfaced in the Accounting & System Management dashboards.
