import { Navigate, Route, Routes } from 'react-router-dom';
import { ProtectedRoute } from '../auth/ProtectedRoute';
import { ChartOfAccountsPage } from '../features/accounting/pages/ChartOfAccountsPage';
import { AssistantPage } from '../features/assistant/AssistantPage';
import { GeneralLedgerPage } from '../features/accounting/pages/GeneralLedgerPage';
import { JournalEntriesPage } from '../features/accounting/pages/JournalEntriesPage';
import { JournalEntryDetailPage } from '../features/accounting/pages/JournalEntryDetailPage';
import { JournalEntryFormPage } from '../features/accounting/pages/JournalEntryFormPage';
import { TrialBalancePage } from '../features/accounting/pages/TrialBalancePage';
import { LoginPage } from '../features/auth/LoginPage';
import { CategoriesPage } from '../features/catalog/pages/CategoriesPage';
import { ProductDetailPage } from '../features/catalog/pages/ProductDetailPage';
import { ProductsPage } from '../features/catalog/pages/ProductsPage';
import { UnitsPage } from '../features/catalog/pages/UnitsPage';
import { DashboardPage } from '../features/dashboard/DashboardPage';
import { RolesPage } from '../features/identity/pages/RolesPage';
import { UsersPage } from '../features/identity/pages/UsersPage';
import { InventoryDashboardPage } from '../features/inventory/pages/InventoryDashboardPage';
import { ProductInventoryDetailPage } from '../features/inventory/pages/ProductInventoryDetailPage';
import { ReconciliationPage } from '../features/inventory/pages/ReconciliationPage';
import { StockMovementsPage } from '../features/inventory/pages/StockMovementsPage';
import { StockOperationsPage } from '../features/inventory/pages/StockOperationsPage';
import { StockOverviewPage } from '../features/inventory/pages/StockOverviewPage';
import { TransfersPage } from '../features/inventory/pages/TransfersPage';
import { WarehouseDetailPage } from '../features/inventory/pages/WarehouseDetailPage';
import { WarehousesPage } from '../features/inventory/pages/WarehousesPage';
import { FiscalCalendarPage } from '../features/organization/pages/FiscalCalendarPage';
import { NumberSequencesPage } from '../features/organization/pages/NumberSequencesPage';
import { OrganizationSettingsPage } from '../features/organization/pages/OrganizationSettingsPage';
import { PurchaseBillDetailPage } from '../features/purchasing/pages/PurchaseBillDetailPage';
import { PurchaseBillsPage } from '../features/purchasing/pages/PurchaseBillsPage';
import { PurchaseOrderDetailPage } from '../features/purchasing/pages/PurchaseOrderDetailPage';
import { PurchaseOrdersPage } from '../features/purchasing/pages/PurchaseOrdersPage';
import { SupplierDetailPage } from '../features/purchasing/pages/SupplierDetailPage';
import { SupplierPaymentDetailPage } from '../features/purchasing/pages/SupplierPaymentDetailPage';
import { SupplierPaymentsPage } from '../features/purchasing/pages/SupplierPaymentsPage';
import { SuppliersPage } from '../features/purchasing/pages/SuppliersPage';
import { CustomerDetailPage } from '../features/sales/pages/CustomerDetailPage';
import { CustomerPaymentDetailPage } from '../features/sales/pages/CustomerPaymentDetailPage';
import { CustomerPaymentsPage } from '../features/sales/pages/CustomerPaymentsPage';
import { CustomersPage } from '../features/sales/pages/CustomersPage';
import { QuotationsPage } from '../features/sales/pages/QuotationsPage';
import { SalesInvoiceDetailPage } from '../features/sales/pages/SalesInvoiceDetailPage';
import { SalesInvoicesPage } from '../features/sales/pages/SalesInvoicesPage';
import { SalesOrderDetailPage } from '../features/sales/pages/SalesOrderDetailPage';
import { SalesOrdersPage } from '../features/sales/pages/SalesOrdersPage';
import { AccessDeniedPage } from '../features/system/AccessDeniedPage';
import { NotFoundPage } from '../features/system/NotFoundPage';
import { AppShell } from '../layouts/AppShell';

export function AppRoutes() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />

      <Route
        element={
          <ProtectedRoute>
            <AppShell />
          </ProtectedRoute>
        }
      >
        <Route path="/" element={<DashboardPage />} />
        <Route path="/forbidden" element={<AccessDeniedPage />} />

        {/* Catalog */}
        <Route
          path="/catalog/products"
          element={
            <ProtectedRoute requiredPermission="catalog.products.read">
              <ProductsPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/catalog/products/:productId"
          element={
            <ProtectedRoute requiredPermission="catalog.products.read">
              <ProductDetailPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/catalog/categories"
          element={
            <ProtectedRoute requiredPermission="catalog.categories.read">
              <CategoriesPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/catalog/units"
          element={
            <ProtectedRoute requiredPermission="catalog.units.read">
              <UnitsPage />
            </ProtectedRoute>
          }
        />

        {/* Legacy /inventory/* redirects for Catalog */}
        <Route path="/inventory/products" element={<Navigate to="/catalog/products" replace />} />
        <Route path="/inventory/categories" element={<Navigate to="/catalog/categories" replace />} />
        <Route path="/inventory/units" element={<Navigate to="/catalog/units" replace />} />

        {/* Inventory */}
        <Route
          path="/inventory/dashboard"
          element={
            <ProtectedRoute requiredPermission="inventory.stock.read">
              <InventoryDashboardPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/inventory/warehouses"
          element={
            <ProtectedRoute requiredPermission="inventory.warehouses.read">
              <WarehousesPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/inventory/warehouses/:warehouseId"
          element={
            <ProtectedRoute requiredPermission="inventory.warehouses.read">
              <WarehouseDetailPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/inventory/stock"
          element={
            <ProtectedRoute requiredPermission="inventory.stock.read">
              <StockOverviewPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/inventory/products/:productId"
          element={
            <ProtectedRoute requiredPermission="inventory.stock.read">
              <ProductInventoryDetailPage />
            </ProtectedRoute>
          }
        />
        <Route path="/inventory/operations" element={<StockOperationsPage />} />
        <Route
          path="/inventory/transfers"
          element={
            <ProtectedRoute requiredPermission="inventory.stock.read">
              <TransfersPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/inventory/movements"
          element={
            <ProtectedRoute requiredPermission="inventory.stock.read">
              <StockMovementsPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/inventory/reconciliation"
          element={
            <ProtectedRoute requiredPermission="inventory.stock.read">
              <ReconciliationPage />
            </ProtectedRoute>
          }
        />

        {/* Purchasing */}
        <Route
          path="/purchasing/suppliers"
          element={
            <ProtectedRoute requiredPermission="purchasing.suppliers.read">
              <SuppliersPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/purchasing/suppliers/:id"
          element={
            <ProtectedRoute requiredPermission="purchasing.suppliers.read">
              <SupplierDetailPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/purchasing/orders"
          element={
            <ProtectedRoute requiredPermission="purchasing.orders.read">
              <PurchaseOrdersPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/purchasing/orders/:id"
          element={
            <ProtectedRoute requiredPermission="purchasing.orders.read">
              <PurchaseOrderDetailPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/purchasing/bills"
          element={
            <ProtectedRoute requiredPermission="purchasing.bills.read">
              <PurchaseBillsPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/purchasing/bills/:id"
          element={
            <ProtectedRoute requiredPermission="purchasing.bills.read">
              <PurchaseBillDetailPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/purchasing/payments"
          element={
            <ProtectedRoute requiredPermission="purchasing.payments.read">
              <SupplierPaymentsPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/purchasing/payments/:id"
          element={
            <ProtectedRoute requiredPermission="purchasing.payments.read">
              <SupplierPaymentDetailPage />
            </ProtectedRoute>
          }
        />

        {/* Sales */}
        <Route
          path="/sales/customers"
          element={
            <ProtectedRoute requiredPermission="sales.customers.read">
              <CustomersPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/sales/customers/:id"
          element={
            <ProtectedRoute requiredPermission="sales.customers.read">
              <CustomerDetailPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/sales/quotations"
          element={
            <ProtectedRoute requiredPermission="sales.quotations.read">
              <QuotationsPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/sales/orders"
          element={
            <ProtectedRoute requiredPermission="sales.orders.read">
              <SalesOrdersPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/sales/orders/:id"
          element={
            <ProtectedRoute requiredPermission="sales.orders.read">
              <SalesOrderDetailPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/sales/invoices"
          element={
            <ProtectedRoute requiredPermission="sales.invoices.read">
              <SalesInvoicesPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/sales/invoices/:id"
          element={
            <ProtectedRoute requiredPermission="sales.invoices.read">
              <SalesInvoiceDetailPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/sales/payments"
          element={
            <ProtectedRoute requiredPermission="sales.payments.read">
              <CustomerPaymentsPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/sales/payments/:id"
          element={
            <ProtectedRoute requiredPermission="sales.payments.read">
              <CustomerPaymentDetailPage />
            </ProtectedRoute>
          }
        />

        {/* Accounting */}
        <Route
          path="/accounting/accounts"
          element={
            <ProtectedRoute requiredPermission="accounting.accounts.read">
              <ChartOfAccountsPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/accounting/journals"
          element={
            <ProtectedRoute requiredPermission="accounting.journals.read">
              <JournalEntriesPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/accounting/journals/new"
          element={
            <ProtectedRoute requiredPermission="accounting.journals.manage">
              <JournalEntryFormPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/accounting/journals/:id"
          element={
            <ProtectedRoute requiredPermission="accounting.journals.read">
              <JournalEntryDetailPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/accounting/journals/:id/edit"
          element={
            <ProtectedRoute requiredPermission="accounting.journals.manage">
              <JournalEntryFormPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/accounting/reports/general-ledger"
          element={
            <ProtectedRoute requiredPermission="accounting.journals.read">
              <GeneralLedgerPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/accounting/reports/trial-balance"
          element={
            <ProtectedRoute requiredPermission="accounting.accounts.read">
              <TrialBalancePage />
            </ProtectedRoute>
          }
        />

        {/* Organization */}
        <Route
          path="/organization/settings"
          element={
            <ProtectedRoute requiredPermission="organization.company.read">
              <OrganizationSettingsPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/organization/fiscal-calendar"
          element={
            <ProtectedRoute requiredPermission="organization.fiscal_calendar.read">
              <FiscalCalendarPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/organization/number-sequences"
          element={
            <ProtectedRoute requiredPermission="organization.sequences.read">
              <NumberSequencesPage />
            </ProtectedRoute>
          }
        />

        {/* Identity */}
        <Route
          path="/identity/users"
          element={
            <ProtectedRoute requiredPermission="identity.users.read">
              <UsersPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/identity/roles"
          element={
            <ProtectedRoute requiredPermission="identity.roles.read">
              <RolesPage />
            </ProtectedRoute>
          }
        />

        {/* Intelligence */}
        <Route
          path="/assistant"
          element={
            <ProtectedRoute requiredPermission="assistant.query">
              <AssistantPage />
            </ProtectedRoute>
          }
        />
      </Route>

      <Route path="*" element={<NotFoundPage />} />
    </Routes>
  );
}
