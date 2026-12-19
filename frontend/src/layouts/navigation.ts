export interface NavItem {
  label: string;
  to: string;
  requiredPermission?: string;
}

export interface NavSection {
  title: string;
  items: NavItem[];
}

export const ERP_NAVIGATION: NavSection[] = [
  {
    title: 'Overview',
    items: [{ label: 'Dashboard', to: '/' }]
  },
  {
    title: 'Intelligence',
    items: [{ label: 'AI Assistant', to: '/assistant', requiredPermission: 'assistant.query' }]
  },
  {
    title: 'Catalog',
    items: [
      { label: 'Products', to: '/catalog/products', requiredPermission: 'catalog.products.read' },
      { label: 'Categories', to: '/catalog/categories', requiredPermission: 'catalog.categories.read' },
      { label: 'Units', to: '/catalog/units', requiredPermission: 'catalog.units.read' }
    ]
  },
  {
    title: 'Inventory',
    items: [
      { label: 'Inventory Dashboard', to: '/inventory/dashboard', requiredPermission: 'inventory.stock.read' },
      { label: 'Warehouses', to: '/inventory/warehouses', requiredPermission: 'inventory.warehouses.read' },
      { label: 'Stock', to: '/inventory/stock', requiredPermission: 'inventory.stock.read' },
      { label: 'Stock Operations', to: '/inventory/operations', requiredPermission: 'inventory.stock.receive' },
      { label: 'Transfers', to: '/inventory/transfers', requiredPermission: 'inventory.stock.transfer' },
      { label: 'Stock Movements', to: '/inventory/movements', requiredPermission: 'inventory.stock.read' },
      { label: 'Reconciliation', to: '/inventory/reconciliation', requiredPermission: 'inventory.stock.read' }
    ]
  },
  {
    title: 'Purchasing',
    items: [
      { label: 'Suppliers', to: '/purchasing/suppliers', requiredPermission: 'purchasing.suppliers.read' },
      { label: 'Purchase Orders', to: '/purchasing/orders', requiredPermission: 'purchasing.orders.read' },
      { label: 'Purchase Bills', to: '/purchasing/bills', requiredPermission: 'purchasing.bills.read' },
      { label: 'Supplier Payments', to: '/purchasing/payments', requiredPermission: 'purchasing.payments.read' }
    ]
  },
  {
    title: 'Sales',
    items: [
      { label: 'Customers', to: '/sales/customers', requiredPermission: 'sales.customers.read' },
      { label: 'Quotations', to: '/sales/quotations', requiredPermission: 'sales.quotations.read' },
      { label: 'Sales Orders', to: '/sales/orders', requiredPermission: 'sales.orders.read' },
      { label: 'Sales Invoices', to: '/sales/invoices', requiredPermission: 'sales.invoices.read' },
      { label: 'Customer Payments', to: '/sales/payments', requiredPermission: 'sales.payments.read' }
    ]
  },
  {
    title: 'Accounting',
    items: [
      { label: 'Chart of Accounts', to: '/accounting/accounts', requiredPermission: 'accounting.accounts.read' },
      { label: 'Journal Entries', to: '/accounting/journals', requiredPermission: 'accounting.journals.read' },
      { label: 'General Ledger', to: '/accounting/reports/general-ledger', requiredPermission: 'accounting.journals.read' },
      { label: 'Trial Balance', to: '/accounting/reports/trial-balance', requiredPermission: 'accounting.accounts.read' }
    ]
  },
  {
    title: 'Organization',
    items: [
      { label: 'Company Settings', to: '/organization/settings', requiredPermission: 'organization.company.read' },
      { label: 'Fiscal Calendar', to: '/organization/fiscal-calendar', requiredPermission: 'organization.fiscal_calendar.read' },
      { label: 'Number Sequences', to: '/organization/number-sequences', requiredPermission: 'organization.sequences.read' }
    ]
  },
  {
    title: 'Identity & Access',
    items: [
      { label: 'Users', to: '/identity/users', requiredPermission: 'identity.users.read' },
      { label: 'Roles & Permissions', to: '/identity/roles', requiredPermission: 'identity.roles.read' }
    ]
  }
];
