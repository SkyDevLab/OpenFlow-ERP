import { useState } from 'react';
import { NavLink, Outlet, useNavigate } from 'react-router-dom';
import { useAuth } from '../auth/useAuth';
import { usePermission } from '../auth/usePermission';
import { Breadcrumbs } from '../components/Breadcrumbs';
import { ERP_NAVIGATION } from './navigation';

export function AppShell() {
  const { user, logout } = useAuth();
  const { hasPermission } = usePermission();
  const navigate = useNavigate();
  const [sidebarOpen, setSidebarOpen] = useState(false);
  const [menuOpen, setMenuOpen] = useState(false);

  const handleLogout = async () => {
    setMenuOpen(false);
    await logout();
    navigate('/login', { replace: true });
  };

  return (
    <div className="shell">
      <aside className={`sidebar ${sidebarOpen ? 'open' : ''}`} aria-label="Primary navigation">
        <div className="sidebar-brand">OpenFlowErp</div>
        <nav className="sidebar-nav">
          {ERP_NAVIGATION.map((section) => {
            const visibleItems = section.items.filter(
              (item) => !item.requiredPermission || hasPermission(item.requiredPermission)
            );
            if (visibleItems.length === 0) {
              return null;
            }

            return (
              <div key={section.title}>
                <div className="sidebar-section">{section.title}</div>
                {visibleItems.map((item) => (
                  <NavLink
                    key={item.to}
                    to={item.to}
                    end={item.to === '/'}
                    className={({ isActive }) => `nav-link ${isActive ? 'active' : ''}`}
                    onClick={() => setSidebarOpen(false)}
                  >
                    {item.label}
                  </NavLink>
                ))}
              </div>
            );
          })}
        </nav>
      </aside>

      <div className="main-column">
        <header className="topbar">
          <div style={{ display: 'flex', alignItems: 'center', gap: 12 }}>
            <button
              type="button"
              className="btn mobile-menu-btn"
              aria-label="Toggle navigation"
              onClick={() => setSidebarOpen((open) => !open)}
            >
              Menu
            </button>
            <Breadcrumbs />
          </div>

          <div style={{ position: 'relative' }}>
            <button
              type="button"
              className="btn"
              aria-expanded={menuOpen}
              onClick={() => setMenuOpen((open) => !open)}
            >
              <span>{user?.displayName ?? 'Account'}</span>
            </button>
            {menuOpen && (
              <div
                className="card"
                role="menu"
                style={{
                  position: 'absolute',
                  right: 0,
                  top: 'calc(100% + 6px)',
                  minWidth: 220,
                  padding: 12,
                  zIndex: 50
                }}
              >
                <div style={{ fontWeight: 600 }}>{user?.displayName}</div>
                <div style={{ fontSize: 12, color: 'var(--color-text-muted)', marginBottom: 8 }}>
                  {user?.email}
                </div>
                {user && user.roles.length > 0 && (
                  <div style={{ display: 'flex', gap: 4, flexWrap: 'wrap', marginBottom: 10 }}>
                    {user.roles.map((role) => (
                      <span key={role} className="badge">
                        {role}
                      </span>
                    ))}
                  </div>
                )}
                <button
                  type="button"
                  className="btn"
                  style={{ width: '100%' }}
                  onClick={handleLogout}
                >
                  Sign out
                </button>
              </div>
            )}
          </div>
        </header>

        <main className="main-content">
          <Outlet />
        </main>
      </div>
    </div>
  );
}
