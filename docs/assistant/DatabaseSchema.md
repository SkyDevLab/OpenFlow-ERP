# OpenFlow ERP — Database Schema Reference for AI Assistant

OpenFlow ERP uses **PostgreSQL 17** in production with **strict schema-per-module isolation** (one `DbContext` and one PostgreSQL schema per module). SQLite is also supported in local development and lightweight integration tests for `identity`, `catalog`, `inventory`, `purchasing`, `sales`, `accounting`, and `assistant` (while `organization` is PostgreSQL-only).

> **Important:** Cross-module SQL joins are prohibited. Each module's `IModuleQueryHandler` queries only its own `DbContext` and uses `*.Contracts` services when cross-module enrichment (such as product names or company currency) is needed.

---

## 1. `identity` Schema
- **`Users`**: `Id`, `Email`, `DisplayName`, `PasswordHash`, `IsActive`, `CreatedAtUtc`, `UpdatedAtUtc`
- **`Roles`**: `Id`, `Name`, `Description`, `IsSystem`
- **`Permissions`**: `Id`, `Code` (e.g., `sales.invoices.read`), `ModuleName`, `DisplayName`, `Description`
- **`UserRoles` / `RolePermissions`**: Many-to-many RBAC mappings
- **`RefreshTokens` / `PasswordResetTokens`**: Session & recovery tokens (never exposed to Assistant)

## 2. `organization` Schema
- **`CompanyProfiles`**: `Id`, `LegalName`, `TradeName`, `TaxId`, `Address`, `Email`, `Phone`
- **`CompanySettings`**: `Id`, `BaseCurrencyCode` (e.g., `USD`), `DefaultTaxRate`
- **`FiscalYears`**: `Id`, `Code` (e.g., `FY2026`), `StartDate`, `EndDate`, `Status` (`Open`, `Closed`)
- **`FiscalPeriods`**: `Id`, `FiscalYearId`, `PeriodNumber`, `Name`, `StartDate`, `EndDate`, `Status` (`Open`, `Closed`)
- **`NumberSequences`**: `Id`, `DocumentType` (`JE`, `PO`, `GRN`, `PBILL`, `SPAY`, `QT`, `SO`, `SINV`, `CPAY`), `Prefix`, `NextNumber`, `Padding`

## 3. `catalog` Schema
- **`Products`**: `Id`, `Sku`, `Name`, `Description`, `CategoryId`, `UnitOfMeasureId`, `StandardCost`, `SalePrice`, `ReorderLevel`, `IsActive`, `TrackInventory`
- **`ProductCategories`**: `Id`, `Name`, `ParentCategoryId`, `Description`
- **`UnitsOfMeasure`**: `Id`, `Code`, `Name`, `DecimalPlaces`

## 4. `inventory` Schema
- **`Warehouses`**: `Id`, `Code`, `Name`, `IsActive`, `IsDefault`
- **`StorageLocations`**: `Id`, `WarehouseId`, `Code`, `Name`, `IsActive`
- **`StockBalances`**: `Id`, `ProductId`, `WarehouseId`, `StorageLocationId`, `QuantityOnHand`, `QuantityReserved`, `AverageUnitCost`, `TotalValue`
- **`StockMovements`**: `Id`, `ProductId`, `WarehouseId`, `StorageLocationId`, `MovementType` (`OpeningStock`, `Receipt`, `Issue`, `Adjustment`, `TransferOut`, `TransferIn`, `Reversal`), `QuantityDelta`, `UnitCost`, `TotalCost`, `ReferenceDocument`, `OccurredAtUtc`
- **`InventoryValuationHistory`**: `Id`, `ProductId`, `WarehouseId`, `MovementId`, `PreviousQty`, `NewQty`, `PreviousAvgCost`, `NewAvgCost`, `RecordedAtUtc`

## 5. `purchasing` Schema
- **`Suppliers`**: `Id`, `Code`, `Name`, `Email`, `Phone`, `PaymentTermsDays`, `IsActive`
- **`PurchaseOrders`**: `Id`, `OrderNumber`, `SupplierId`, `OrderDate`, `ExpectedDate`, `Status` (`Draft`, `Submitted`, `PartiallyReceived`, `Received`, `Cancelled`), `TotalAmount`
- **`PurchaseOrderLines`**: `Id`, `PurchaseOrderId`, `ProductId`, `QuantityOrdered`, `QuantityReceived`, `UnitPrice`, `LineTotal`
- **`GoodsReceipts`** & **`GoodsReceiptLines`**: `ReceiptNumber`, `PurchaseOrderId`, `WarehouseId`, `ReceiptDate`, `Status`
- **`PurchaseBills`** & **`PurchaseBillLines`**: `Id`, `BillNumber`, `SupplierId`, `PurchaseOrderId`, `BillDate`, `DueDate`, `Status` (`Draft`, `Submitted`, `Posted`, `PartiallyPaid`, `Paid`, `Void`), `SubTotal`, `TaxAmount`, `TotalAmount`, `AmountPaid`, `BalanceDue`
- **`SupplierPayments`** & **`SupplierPaymentAllocations`**: `Id`, `PaymentNumber`, `SupplierId`, `PaymentDate`, `Amount`, `Status`, `AllocatedAmount`

## 6. `sales` Schema
- **`Customers`**: `Id`, `Code`, `Name`, `Email`, `Phone`, `CreditLimit`, `PaymentTermsDays`, `IsActive`
- **`SalesQuotations`**: `Id`, `QuotationNumber`, `CustomerId`, `QuoteDate`, `ValidUntil`, `Status`, `TotalAmount`
- **`SalesOrders`**: `Id`, `OrderNumber`, `CustomerId`, `OrderDate`, `Status` (`Draft`, `Confirmed`, `Delivered`, `Invoiced`, `Cancelled`), `TotalAmount`
- **`SalesDeliveryNotes`**: `Id`, `DeliveryNumber`, `SalesOrderId`, `WarehouseId`, `DeliveryDate`, `Status`
- **`SalesInvoices`** & **`SalesInvoiceLines`**: `Id`, `InvoiceNumber`, `CustomerId`, `SalesOrderId`, `InvoiceDate`, `DueDate`, `Status` (`Draft`, `Submitted`, `Posted`, `PartiallyPaid`, `Paid`, `Void`), `SubTotal`, `TaxAmount`, `TotalAmount`, `AmountPaid`, `BalanceDue`
- **`CustomerPayments`** & **`CustomerPaymentAllocations`**: `Id`, `PaymentNumber`, `CustomerId`, `PaymentDate`, `Amount`, `Status`, `AllocatedAmount`

## 7. `accounting` Schema
- **`Accounts`**: `Id`, `Code` (e.g., `1010`, `1200`, `2100`, `4100`, `5100`), `Name`, `AccountType` (`Asset`, `Liability`, `Equity`, `Revenue`, `Expense`), `IsControlAccount`, `IsActive`
- **`JournalEntries`**: `Id`, `EntryNumber`, `EntryDate`, `FiscalPeriodId`, `Description`, `SourceModule`, `SourceDocumentNumber`, `Status` (`Draft`, `Posted`, `Reversed`), `TotalDebit`, `TotalCredit`
- **`JournalLines`**: `Id`, `JournalEntryId`, `AccountId`, `DebitAmount`, `CreditAmount`, `Memo`
