import { Link } from 'react-router-dom';
import { PermissionGate } from '../../auth/PermissionGate';
import { useAuth } from '../../auth/useAuth';
import { PageHeader } from '../../components/PageHeader';

export function DashboardPage() {
  const { user } = useAuth();

  return (
    <div>
      <PageHeader
        title="Dashboard"
        subtitle={`Signed in as ${user?.displayName ?? 'User'} (${user?.email ?? ''})`}
      />

      <div
        style={{
          display: 'grid',
          gridTemplateColumns: 'repeat(auto-fit, minmax(260px, 1fr))',
          gap: 16
        }}
      >
        <div className="card">
          <h2 style={{ margin: '0 0 8px', fontSize: 16 }}>Account & Roles</h2>
          <p style={{ margin: '0 0 12px', color: 'var(--color-text-muted)' }}>
            Assigned roles and effective permissions synchronized from Identity.
          </p>
          <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
            {user?.roles.length ? (
              user.roles.map((role) => (
                <span key={role} className="badge">
                  {role}
                </span>
              ))
            ) : (
              <span style={{ color: 'var(--color-text-muted)' }}>No roles assigned</span>
            )}
          </div>
        </div>

        <PermissionGate
          anyOf={[
            'catalog.products.read',
            'catalog.categories.read',
            'catalog.units.read'
          ]}
        >
          <div className="card">
            <h2 style={{ margin: '0 0 8px', fontSize: 16 }}>Catalog Module</h2>
            <p style={{ margin: '0 0 12px', color: 'var(--color-text-muted)' }}>
              Manage products, categories, and units of measure.
            </p>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
              <PermissionGate permission="catalog.products.read">
                <Link to="/catalog/products">Products</Link>
              </PermissionGate>
              <PermissionGate permission="catalog.categories.read">
                <Link to="/catalog/categories">Categories</Link>
              </PermissionGate>
              <PermissionGate permission="catalog.units.read">
                <Link to="/catalog/units">Units of Measure</Link>
              </PermissionGate>
            </div>
          </div>
        </PermissionGate>

        <PermissionGate
          anyOf={[
            'inventory.stock.read',
            'inventory.warehouses.read'
          ]}
        >
          <div className="card">
            <h2 style={{ margin: '0 0 8px', fontSize: 16 }}>Inventory Module</h2>
            <p style={{ margin: '0 0 12px', color: 'var(--color-text-muted)' }}>
              Access inventory valuation, stock balances, warehouses, and operations.
            </p>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
              <PermissionGate permission="inventory.stock.read">
                <Link to="/inventory/dashboard">Inventory Dashboard</Link>
              </PermissionGate>
              <PermissionGate permission="inventory.stock.read">
                <Link to="/inventory/stock">Stock Overview</Link>
              </PermissionGate>
              <PermissionGate permission="inventory.stock.receive">
                <Link to="/inventory/operations">Stock Operations</Link>
              </PermissionGate>
              <PermissionGate permission="inventory.stock.transfer">
                <Link to="/inventory/transfers">Transfers</Link>
              </PermissionGate>
              <PermissionGate permission="inventory.stock.read">
                <Link to="/inventory/movements">Stock Movements</Link>
              </PermissionGate>
              <PermissionGate permission="inventory.stock.read">
                <Link to="/inventory/reconciliation">Reconciliation</Link>
              </PermissionGate>
              <PermissionGate permission="inventory.warehouses.read">
                <Link to="/inventory/warehouses">Warehouses</Link>
              </PermissionGate>
            </div>
          </div>
        </PermissionGate>

        <PermissionGate
          anyOf={[
            'organization.company.read',
            'organization.fiscal_calendar.read'
          ]}
        >
          <div className="card">
            <h2 style={{ margin: '0 0 8px', fontSize: 16 }}>Organization Module</h2>
            <p style={{ margin: '0 0 12px', color: 'var(--color-text-muted)' }}>
              Configure company profile, base currency, and fiscal calendar.
            </p>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
              <PermissionGate permission="organization.company.read">
                <Link to="/organization/settings">Company Settings</Link>
              </PermissionGate>
              <PermissionGate permission="organization.fiscal_calendar.read">
                <Link to="/organization/fiscal-calendar">Fiscal Calendar</Link>
              </PermissionGate>
              <PermissionGate permission="organization.sequences.read">
                <Link to="/organization/number-sequences">Number Sequences</Link>
              </PermissionGate>
            </div>
          </div>
        </PermissionGate>

        <PermissionGate anyOf={['purchasing.suppliers.read', 'purchasing.orders.read', 'purchasing.bills.read', 'purchasing.payments.read']}>
          <div className="card">
            <h2 style={{ margin: '0 0 8px', fontSize: 16 }}>Purchasing Module</h2>
            <p style={{ margin: '0 0 12px', color: 'var(--color-text-muted)' }}>
              Manage suppliers, purchase orders, bills, and payments.
            </p>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
              <PermissionGate permission="purchasing.suppliers.read">
                <Link to="/purchasing/suppliers">Suppliers</Link>
              </PermissionGate>
              <PermissionGate permission="purchasing.orders.read">
                <Link to="/purchasing/orders">Purchase Orders</Link>
              </PermissionGate>
              <PermissionGate permission="purchasing.bills.read">
                <Link to="/purchasing/bills">Purchase Bills</Link>
              </PermissionGate>
              <PermissionGate permission="purchasing.payments.read">
                <Link to="/purchasing/payments">Supplier Payments</Link>
              </PermissionGate>
            </div>
          </div>
        </PermissionGate>

        <PermissionGate anyOf={['sales.customers.read', 'sales.quotations.read', 'sales.orders.read', 'sales.invoices.read', 'sales.payments.read']}>
          <div className="card">
            <h2 style={{ margin: '0 0 8px', fontSize: 16 }}>Sales Module</h2>
            <p style={{ margin: '0 0 12px', color: 'var(--color-text-muted)' }}>
              Manage customers, quotations, sales orders, invoices, and receipts.
            </p>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
              <PermissionGate permission="sales.customers.read">
                <Link to="/sales/customers">Customers</Link>
              </PermissionGate>
              <PermissionGate permission="sales.quotations.read">
                <Link to="/sales/quotations">Quotations</Link>
              </PermissionGate>
              <PermissionGate permission="sales.orders.read">
                <Link to="/sales/orders">Sales Orders</Link>
              </PermissionGate>
              <PermissionGate permission="sales.invoices.read">
                <Link to="/sales/invoices">Sales Invoices</Link>
              </PermissionGate>
              <PermissionGate permission="sales.payments.read">
                <Link to="/sales/payments">Customer Payments</Link>
              </PermissionGate>
            </div>
          </div>
        </PermissionGate>

        <PermissionGate anyOf={['identity.users.read', 'identity.roles.read']}>
          <div className="card">
            <h2 style={{ margin: '0 0 8px', fontSize: 16 }}>Identity & Access</h2>
            <p style={{ margin: '0 0 12px', color: 'var(--color-text-muted)' }}>
              Manage user accounts, roles, and module permissions.
            </p>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
              <PermissionGate permission="identity.users.read">
                <Link to="/identity/users">Users</Link>
              </PermissionGate>
              <PermissionGate permission="identity.roles.read">
                <Link to="/identity/roles">Roles & Permissions</Link>
              </PermissionGate>
            </div>
          </div>
        </PermissionGate>
      </div>
    </div>
  );
}
