# Domain Model — OpenFlow ERP

## 1. Domain Modeling Principles

- **Aggregate Roots & Encapsulation**: All entities inherit from `EntityBase` (`Guid Id`, `DateTimeOffset CreatedAtUtc`, `DateTimeOffset? UpdatedAtUtc`). State transitions occur through explicit domain methods (never public property setters) that enforce invariants and throw module-specific domain exceptions.
- **Cross-Module References by ID + Snapshot**: Modules never hold navigation properties to entities in another module. Cross-module references store the target `Guid` (e.g., `ProductId`, `CustomerId`, `JournalEntryId`) plus immutable point-in-time snapshots (e.g., `Sku`, `ProductName`, `UnitPrice`, `CurrencyCode`) where historical documents must remain stable even if master data changes later.
- **Immutable Ledgers**: `StockMovement` (Inventory), `JournalEntry` (Accounting, once `Posted`), and `SecurityAuditLog` (Identity) are append-only. Corrections are performed via compensating entries (adjustments or reversals), never in-place mutation or deletion.

## 2. Module Domain Models

### 2.1 Identity
- `UserAccount`: `Email`, `NormalizedEmail`, `DisplayName`, `PasswordHash`, `SecurityStamp`, `IsActive`, `AccessFailedCount`, `LockoutEndUtc`, `LastLoginAtUtc`.
- `Role`: `Name`, `NormalizedName`, `Description`, `IsSystem`.
- `Permission`: `Code`, `ModuleName`, `DisplayName`, `Description`.
- `UserRole`, `RolePermission`: join entities.
- `RefreshToken`: `UserId`, `TokenHash`, `ExpiresAtUtc`, `RevokedAtUtc`, `ReplacedByTokenId`.
- `PasswordResetToken`, `SecurityAuditLog`.

### 2.2 Organization
- `CompanyProfile` (singleton aggregate): `LegalName`, `TradeName`, `TaxId`, `Address`, `Phone`, `Email`, `Website`.
- `CompanySettings` (singleton aggregate): `BaseCurrencyCode` (ISO 4217), `FiscalYearStartMonth` (1–12), `DefaultTimezoneId`, `DateFormat`, `AllowOptionalAdjustmentPeriod`, `IsInitialized`.
- `FiscalYear`: `Name`, `StartDate`, `EndDate`, `Status` (`Open`, `Closed`).
- `FiscalPeriod`: `FiscalYearId`, `PeriodNumber` (1–12, or 13 when `IsAdjustmentPeriod = true`), `Name`, `StartDate`, `EndDate`, `IsAdjustmentPeriod`, `Status` (`Open`, `SoftClosed`, `HardClosed`).
- `NumberSequence`: `DocumentType` (e.g., `SalesOrder`, `PurchaseOrder`, `GoodsReceipt`, `DeliveryNote`, `CustomerInvoice`, `SupplierBill`, `JournalEntry`, `Payment`), `Prefix`, `NextNumber`, `PaddingLength`, `ResetPolicy` (`None`, `Yearly`). Allocates unique, concurrency-safe numbers (not gapless).

### 2.3 Catalog
- `ProductCategory`: `Name`, `Description`, `ParentCategoryId` (self-FK), `IsActive`.
- `UnitOfMeasure`: `Name`, `Abbreviation`, `Precision` (0–6), `IsActive`.
- `Product`: `Sku` (unique), `Name`, `Description`, `ProductType` (`Stockable`, `Service`, `Consumable`), `CategoryId`, `BaseUnitOfMeasureId`, `DefaultSalesPrice`, `DefaultPurchaseCost`, `TaxCategoryCode`, `IsActive`.

### 2.4 Inventory
- `Warehouse`: `Code` (unique), `Name`, `IsActive`.
- `StorageLocation`: `WarehouseId`, `Code`, `Name`, `IsActive`.
- `StockBalance`: `ProductId` (Catalog ID), `WarehouseId`, `StorageLocationId?`, `QuantityOnHand` (`>= 0`), `AverageUnitCost` (`>= 0`), `TotalValue` (`QuantityOnHand * AverageUnitCost`), `Version` (`long` concurrency token).
- `StockMovement` (append-only): `ProductId`, `WarehouseId`, `StorageLocationId?`, `MovementType` (`Opening`, `Receive`, `Issue`, `AdjustIn`, `AdjustOut`, `TransferOut`, `TransferIn`, `TransferReversal`), `Quantity` (`> 0`), `UnitCost`, `TotalCost`, `ReferenceNumber`, `SourceDocumentType`, `SourceDocumentId`, `TransferGroupId?`, `ReversedMovementId?`, `OccurredAtUtc`.
- `StockOperationIdempotency`: `IdempotencyKey` (unique), `OperationType`, `RequestHash`, `ResponseStatusCode`, `ResponsePayloadJson`.

### 2.5 Purchasing
- `Supplier`: `Code` (unique), `Name`, `TaxId`, `Email`, `PaymentTermDays`, `CurrencyCode`, `IsActive`.
- `PurchaseOrder` & `PurchaseOrderLine`:
  - Status: `Draft` -> `Confirmed` -> `PartiallyReceived` -> `Received` -> `Closed` (or `Cancelled` from `Draft`/`Confirmed` with no receipts).
  - Fields: `OrderNumber`, `SupplierId`, `OrderDate`, `ExpectedDate`, `CurrencyCode`, `ExchangeRate`, `Status`, `TotalNet`, `TotalTax`, `TotalGross`.
- `GoodsReceipt` & `GoodsReceiptLine`:
  - Status: `Draft` -> `Posted` -> `Reversed`.
  - Links to `PurchaseOrderId`, `WarehouseId`, `StockMovementId`s, and `JournalEntryId` (GRNI accrual).
- `SupplierBill` & `SupplierBillLine`:
  - Status: `Draft` -> `Posted` -> `PartiallyPaid` -> `Paid` (or `Voided` via reversal).
  - Links to `SupplierId`, optional `PurchaseOrderId`/`GoodsReceiptId`, `JournalEntryId`, `PayableItemId`.

### 2.6 Sales
- `Customer`: `Code` (unique), `Name`, `TaxId`, `Email`, `PaymentTermDays`, `CurrencyCode`, `CreditLimit?`, `IsActive`.
- `SalesOrder` & `SalesOrderLine`:
  - Status: `Draft` -> `Confirmed` -> `PartiallyDelivered` -> `Delivered` -> `Closed` (or `Cancelled` from `Draft`/`Confirmed` with no deliveries).
- `DeliveryNote` & `DeliveryNoteLine`:
  - Status: `Draft` -> `Posted` -> `Reversed`.
  - Links to `SalesOrderId`, `WarehouseId`, `StockMovementId`s, and `JournalEntryId` (COGS).
- `CustomerInvoice` & `CustomerInvoiceLine`:
  - Status: `Draft` -> `Posted` -> `PartiallyPaid` -> `Paid` (or `Voided` via credit/reversal).
  - Links to `CustomerId`, optional `SalesOrderId`/`DeliveryNoteId`, `JournalEntryId`, `ReceivableItemId`.

### 2.7 Accounting
- `Account`: `Code` (unique), `Name`, `AccountType` (`Asset`, `Liability`, `Equity`, `Revenue`, `Expense`), `NormalBalance` (`Debit`, `Credit`), `ParentAccountId?`, `IsControlAccount`, `IsPostingAllowed`, `IsActive`.
- `FiscalYear`: `Name`, `StartDate`, `EndDate`, `Status` (`Open`, `Closed`).
- `FiscalPeriod`: `FiscalYearId`, `PeriodNumber` (1–13), `Name`, `StartDate`, `EndDate`, `Status` (`Open`, `SoftClosed`, `HardClosed`).
- `JournalEntry` & `JournalLine`:
  - Status: `Draft` -> `Posted` -> `Reversed` (status flag on original; original lines remain immutable; a new reversing `JournalEntry` is created with `ReversalOfEntryId`).
  - `JournalEntry`: `EntryNumber`, `PostingDate`, `FiscalPeriodId`, `Description`, `SourceModule`, `SourceDocumentType`, `SourceDocumentId`, `CurrencyCode`, `ExchangeRate`, `Status`, `PostedAtUtc`, `PostedByUserId`, `ReversalOfEntryId?`, `ReversedByEntryId?`.
  - `JournalLine`: `LineNumber`, `AccountId`, `DebitBase`, `CreditBase`, `DebitForeign`, `CreditForeign`, `CurrencyCode`, `PartyType?` (`Customer`/`Supplier`), `PartyId?`, `TaxRateId?`, `Memo`.
- `TaxRate`: `Code`, `Name`, `RatePercent`, `TaxType` (`Sales`, `Purchase`, `Both`), `OutputTaxAccountId`, `InputTaxAccountId`, `IsActive`.
- `Currency` & `ExchangeRate`: `Code` (ISO 4217), `Name`, `DecimalPlaces`, `FromCurrency`, `ToCurrency`, `Rate`, `EffectiveDate`.
- `ReceivableItem` (AR subledger) & `PayableItem` (AP subledger): `PartyId`, `SourceDocumentId`, `DocumentNumber`, `DueDate`, `OriginalAmountBase`, `OpenAmountBase`, `OriginalAmountForeign`, `OpenAmountForeign`, `CurrencyCode`, `Status` (`Open`, `PartiallySettled`, `Settled`).
- `Payment` & `PaymentAllocation`: `PaymentNumber`, `Direction` (`Inbound`, `Outbound`), `PartyType`, `PartyId`, `BankOrCashAccountId`, `PaymentDate`, `CurrencyCode`, `ExchangeRate`, `AmountForeign`, `AmountBase`, `Status` (`Draft`, `Posted`, `Reversed`), `JournalEntryId`.
- `AccountingPostingIdempotency`, `AccountingAuditLog`.

### 2.8 System Management
- `SystemSetting`: `Key` (unique), `Value`, `Category`, `Description`, `UpdatedByUserId`.
- `OutboxMessage` (per-module or centralized view): `EventId`, `EventType`, `PayloadJson`, `OccurredAtUtc`, `ProcessedAtUtc?`, `RetryCount`, `LastError?`, `Status` (`Pending`, `Processed`, `DeadLetter`).

## 3. Core Document State Machines

```mermaid
stateDiagram-v2
    [*] --> Draft
    Draft --> Posted : Post (validates period, balance, stock)
    Draft --> Cancelled : Cancel
    Posted --> Reversed : Reverse (creates compensating entry)
```

For Invoices & Bills:
```mermaid
stateDiagram-v2
    [*] --> Draft
    Draft --> Posted : Post (creates AR/AP + GL JournalEntry)
    Posted --> PartiallyPaid : Allocate partial payment
    PartiallyPaid --> Paid : Allocate remaining balance
    Posted --> Paid : Allocate full payment
    Posted --> Reversed : Credit / Void (only if unallocated)
```
