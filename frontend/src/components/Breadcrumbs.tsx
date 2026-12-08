import { Link, useLocation } from 'react-router-dom';

const LABEL_MAP: Record<string, string> = {
  inventory: 'Inventory',
  dashboard: 'Dashboard',
  stock: 'Stock Overview',
  operations: 'Stock Operations',
  transfers: 'Transfers',
  movements: 'Stock Movements',
  reconciliation: 'Reconciliation',
  warehouses: 'Warehouses',
  catalog: 'Catalog',
  products: 'Products',
  categories: 'Categories',
  units: 'Units of Measure',
  organization: 'Organization',
  settings: 'Company Settings',
  'fiscal-calendar': 'Fiscal Calendar',
  'number-sequences': 'Number Sequences',
  purchasing: 'Purchasing',
  suppliers: 'Suppliers',
  orders: 'Orders',
  sales: 'Sales',
  customers: 'Customers',
  quotations: 'Quotations',
  identity: 'Identity & Access',
  users: 'Users',
  roles: 'Roles & Permissions',
  accounting: 'Accounting',
  accounts: 'Chart of Accounts',
  journals: 'Journal Entries',
  invoices: 'Sales Invoices',
  bills: 'Purchase Bills',
  payments: 'Payments',
  reports: 'Reports',
  'general-ledger': 'General Ledger',
  'trial-balance': 'Trial Balance',
  new: 'New',
  edit: 'Edit',
  forbidden: 'Access Denied'
};

export function Breadcrumbs() {
  const { pathname } = useLocation();
  const segments = pathname.split('/').filter(Boolean);

  if (segments.length === 0) {
    return (
      <nav aria-label="Breadcrumb" style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>
        <span>Dashboard</span>
      </nav>
    );
  }

  return (
    <nav aria-label="Breadcrumb" style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>
      <Link to="/">Dashboard</Link>
      {segments.map((seg, index) => {
        const path = '/' + segments.slice(0, index + 1).join('/');
        const label = LABEL_MAP[seg] ?? seg;
        const isLast = index === segments.length - 1;
        return (
          <span key={path}>
            {' / '}
            {isLast ? <span style={{ color: 'var(--color-text)', fontWeight: 500 }}>{label}</span> : <Link to={path}>{label}</Link>}
          </span>
        );
      })}
    </nav>
  );
}
