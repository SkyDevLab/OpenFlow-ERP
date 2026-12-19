# OpenFlow ERP AI Assistant — Module Registry Design

## 1. Overview
OpenFlow ERP uses a **self-describing module registry** defined in `OpenFlowErp.Core.AI` (`AssistantContracts.cs`). Each business module that participates in the AI Assistant registers:
1. An `IAiModuleMetadataProvider` describing its identity, enablement, business terms, entities, supported intents, and business rules.
2. One or more `IModuleQueryHandler` implementations that execute validated `QueryPlan` objects against that module's own read-only data.

`AssistantOrchestrator` discovers all registered providers and handlers via .NET Dependency Injection (`IEnumerable<IAiModuleMetadataProvider>` and `IEnumerable<IModuleQueryHandler>`).

---

## 2. Core Contracts (`OpenFlowErp.Core.AI`)

### `IAiModuleMetadataProvider`
```csharp
public interface IAiModuleMetadataProvider
{
    ModuleMetadata GetMetadata();
}
```
Returns `ModuleMetadata`:
- `ModuleId` (`string`): Canonical lowercase module identifier (e.g., `inventory`, `sales`, `purchasing`, `accounting`, `catalog`, `organization`, `identity`).
- `ModuleName` (`string`): Human-readable display name.
- `IsEnabled` (`bool`): Runtime/configuration flag. Disabled modules are excluded from `AssistantContext.EnabledModules` and rejected by `QueryPlanValidator`.
- `Description` (`string`): Concise summary of module responsibilities.
- `BusinessTerms` (`IReadOnlyList<string>`): Domain vocabulary and synonyms used by both Lite and Smart providers.
- `Entities` (`IReadOnlyList<EntityMetadata>`): Queryable entity names, descriptions, `QueryableFields`, and `Relationships`.
- `SupportedIntents` (`IReadOnlyList<SupportedIntentMetadata>`): Allowlisted intents with `IntentId`, `RequiredPermission`, `Synonyms`, `ExampleQuestions`, `AllowedFilters`, and `AllowedGroupByFields`.
- `BusinessRules` (`IReadOnlyList<string>`): Key domain invariants (e.g., Moving Average Cost, balanced journals).

### `IModuleQueryHandler`
```csharp
public interface IModuleQueryHandler
{
    string ModuleId { get; }
    bool CanHandle(string intent);
    Task<AiResponseData> ExecuteAsync(
        QueryPlan plan,
        AssistantContext context,
        CancellationToken cancellationToken = default);
}
```

---

## 3. Registered ERP Modules

| ModuleId | Schema | Primary Entities | Core Read Permissions |
|---|---|---|---|
| `catalog` | `catalog` | `Product`, `ProductCategory`, `UnitOfMeasure` | `catalog.products.read`, `catalog.categories.read`, `catalog.units.read` |
| `inventory` | `inventory` | `Warehouse`, `StorageLocation`, `StockBalance`, `StockMovement`, `InventoryValuationHistory` | `inventory.stock.read`, `inventory.warehouses.read` |
| `purchasing` | `purchasing` | `Supplier`, `PurchaseOrder`, `GoodsReceipt`, `PurchaseBill`, `SupplierPayment` | `purchasing.suppliers.read`, `purchasing.orders.read`, `purchasing.bills.read`, `purchasing.payments.read` |
| `sales` | `sales` | `Customer`, `SalesQuotation`, `SalesOrder`, `SalesDeliveryNote`, `SalesInvoice`, `CustomerPayment` | `sales.customers.read`, `sales.quotations.read`, `sales.orders.read`, `sales.invoices.read`, `sales.payments.read` |
| `accounting` | `accounting` | `Account`, `JournalEntry`, `JournalLine` | `accounting.accounts.read`, `accounting.journals.read` |
| `organization` | `organization` | `CompanyProfile`, `CompanySettings`, `FiscalYear`, `FiscalPeriod`, `NumberSequence` | `organization.company.read`, `organization.fiscal_calendar.read`, `organization.sequences.read` |
| `identity` | `identity` | `User`, `Role`, `Permission` | `identity.users.read`, `identity.roles.read` |

---

## 4. Discovery & Fallback Behavior
- **Enabled module with handler**: Included in `AssistantContext.EnabledModules`; intents can be planned and executed.
- **Disabled module (`IsEnabled == false`)**: Excluded from `AssistantContext.EnabledModules`. Any `QueryPlan` targeting it is rejected by `QueryPlanValidator`.
- **Unknown module**: Rejected by `QueryPlanValidator` before handler resolution.
- **Enabled module with no matching `IModuleQueryHandler`**: `AssistantOrchestrator` returns a graceful failure/unsupported response indicating no handler is registered for `(Module, Intent)`.
