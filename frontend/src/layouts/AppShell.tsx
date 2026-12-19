import { useEffect, useMemo, useRef, useState } from 'react';
import { NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom';
import { useAuth } from '../auth/useAuth';
import { usePermission } from '../auth/usePermission';
import { Breadcrumbs } from '../components/Breadcrumbs';
import {
  BellIcon,
  BrandLogoIcon,
  ChevronDownIcon,
  HelpIcon,
  HomeIcon,
  MenuIcon,
  SearchIcon,
  SectionIcon
} from '../components/ErpIcons';
import { AssistantDrawer } from '../features/assistant/AssistantDrawer';
import { ERP_NAVIGATION } from './navigation';

function getInitials(name?: string | null): string {
  if (!name) return 'OF';
  const parts = name.trim().split(/\s+/);
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase();
  return `${parts[0][0]}${parts[parts.length - 1][0]}`.toUpperCase();
}

export function AppShell() {
  const { user, logout } = useAuth();
  const { hasPermission } = usePermission();
  const navigate = useNavigate();
  const location = useLocation();
  const [sidebarOpen, setSidebarOpen] = useState(false);
  const [desktopCollapsed, setDesktopCollapsed] = useState(false);
  const [menuOpen, setMenuOpen] = useState(false);
  const [assistantDrawerOpen, setAssistantDrawerOpen] = useState(false);
  const [searchQuery, setSearchQuery] = useState('');
  const [searchFocused, setSearchFocused] = useState(false);
  const searchRef = useRef<HTMLInputElement>(null);

  const [collapsedSections, setCollapsedSections] = useState<Record<string, boolean>>({});

  const visibleSections = useMemo(
    () =>
      ERP_NAVIGATION.map((section) => ({
        ...section,
        items: section.items.filter(
          (item) => !item.requiredPermission || hasPermission(item.requiredPermission)
        )
      })).filter((section) => section.items.length > 0),
    [hasPermission]
  );

  const searchableRoutes = useMemo(
    () =>
      visibleSections.flatMap((section) =>
        section.items.map((item) => ({
          section: section.title,
          label: item.label,
          to: item.to
        }))
      ),
    [visibleSections]
  );

  const searchResults = useMemo(() => {
    const q = searchQuery.trim().toLowerCase();
    if (!q) return searchableRoutes.slice(0, 8);
    return searchableRoutes
      .filter(
        (r) =>
          r.label.toLowerCase().includes(q) ||
          r.section.toLowerCase().includes(q) ||
          r.to.toLowerCase().includes(q)
      )
      .slice(0, 8);
  }, [searchQuery, searchableRoutes]);

  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault();
        searchRef.current?.focus();
      } else if ((e.ctrlKey || e.metaKey) && e.key === '/') {
        if (hasPermission('assistant.query')) {
          e.preventDefault();
          setAssistantDrawerOpen((open) => !open);
        }
      } else if (e.key === 'Escape') {
        setSearchFocused(false);
        setMenuOpen(false);
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [hasPermission]);

  const toggleSection = (title: string) => {
    setCollapsedSections((prev) => ({
      ...prev,
      [title]: !prev[title]
    }));
  };

  const handleLogout = async () => {
    setMenuOpen(false);
    await logout();
    navigate('/login', { replace: true });
  };

  const handleSelectSearch = (to: string) => {
    setSearchQuery('');
    setSearchFocused(false);
    navigate(to);
  };

  return (
    <div className="shell">
      <aside
        className={`sidebar ${sidebarOpen ? 'open' : ''} ${desktopCollapsed ? 'collapsed' : ''}`}
        aria-label="Primary navigation"
      >
        <div className="sidebar-brand">
          <BrandLogoIcon size={34} />
          <div>
            <div className="sidebar-brand-title">OpenFlow ERP</div>
            <div className="sidebar-brand-subtitle">Open Source ERP Platform</div>
          </div>
        </div>

        <nav className="sidebar-nav">
          {visibleSections.map((section) => {
            if (section.title === 'Overview') {
              return section.items.map((item) => (
                <NavLink
                  key={item.to}
                  to={item.to}
                  end={item.to === '/'}
                  className={({ isActive }) => `nav-link ${isActive ? 'active' : ''}`}
                  onClick={() => setSidebarOpen(false)}
                >
                  <HomeIcon size={16} />
                  <span>{item.label}</span>
                </NavLink>
              ));
            }

            const hasActiveChild = section.items.some((item) =>
              location.pathname.startsWith(item.to)
            );
            const isCollapsed = collapsedSections[section.title] && !hasActiveChild;

            return (
              <div key={section.title} className="sidebar-group">
                <button
                  type="button"
                  className="sidebar-section-btn"
                  aria-expanded={!isCollapsed}
                  onClick={() => toggleSection(section.title)}
                >
                  <span className="sidebar-section-label">
                    <SectionIcon title={section.title} />
                    <span>{section.title}</span>
                  </span>
                  <ChevronDownIcon
                    size={14}
                    style={{
                      transform: isCollapsed ? 'rotate(-90deg)' : 'rotate(0deg)',
                      transition: 'transform 0.15s ease',
                      opacity: 0.7
                    }}
                  />
                </button>

                {!isCollapsed && (
                  <div className="sidebar-subnav">
                    {section.items.map((item) => (
                      <NavLink
                        key={item.to}
                        to={item.to}
                        end={item.to === '/'}
                        className={({ isActive }) => `nav-link ${isActive ? 'active' : ''}`}
                        onClick={() => setSidebarOpen(false)}
                      >
                        <span className="nav-link-dot" />
                        <span>{item.label}</span>
                      </NavLink>
                    ))}
                  </div>
                )}
              </div>
            );
          })}
        </nav>
      </aside>

      <div className="main-column">
        <header className="topbar">
          <div className="topbar-left">
            <button
              type="button"
              className="topbar-icon-btn mobile-menu-btn"
              aria-label="Toggle navigation"
              onClick={() => setSidebarOpen((open) => !open)}
            >
              <MenuIcon />
            </button>
            <button
              type="button"
              className="topbar-icon-btn desktop-collapse-btn"
              aria-label="Collapse sidebar"
              onClick={() => setDesktopCollapsed((c) => !c)}
            >
              <MenuIcon />
            </button>
            <Breadcrumbs />
          </div>

          <div className="topbar-right">
            <div className="command-search-wrap">
              <span className="command-search-icon">
                <SearchIcon size={15} />
              </span>
              <input
                ref={searchRef}
                type="search"
                className="command-search-input"
                placeholder="Search (Ctrl + K)"
                aria-label="Quick navigation search"
                value={searchQuery}
                onFocus={() => setSearchFocused(true)}
                onBlur={() => setTimeout(() => setSearchFocused(false), 150)}
                onChange={(e) => {
                  setSearchQuery(e.target.value);
                  setSearchFocused(true);
                }}
                onKeyDown={(e) => {
                  if (e.key === 'Enter' && searchResults.length > 0) {
                    e.preventDefault();
                    handleSelectSearch(searchResults[0].to);
                  }
                }}
              />
              {searchFocused && searchResults.length > 0 && (
                <div className="command-search-dropdown" role="listbox" aria-label="Quick navigation results">
                  {searchResults.map((r) => (
                    <button
                      key={r.to}
                      type="button"
                      className="command-search-item"
                      onMouseDown={(e) => {
                        e.preventDefault();
                        handleSelectSearch(r.to);
                      }}
                    >
                      <span style={{ fontWeight: 600, fontSize: 13 }}>{r.label}</span>
                      <span style={{ fontSize: 11, color: 'var(--color-text-muted)' }}>
                        {r.section}
                      </span>
                    </button>
                  ))}
                </div>
              )}
            </div>

            {hasPermission('assistant.query') && (
              <button
                type="button"
                className="btn btn-primary"
                style={{ padding: '6px 12px', fontSize: 12.5 }}
                aria-expanded={assistantDrawerOpen}
                onClick={() => setAssistantDrawerOpen((open) => !open)}
                title="Toggle AI Assistant (Ctrl + /)"
              >
                <span>AI Assistant</span>
                <kbd className="assistant-kbd-hint">Ctrl+/</kbd>
              </button>
            )}

            {hasPermission('inventory.stock.read') && (
              <button
                type="button"
                className="topbar-icon-btn"
                title="Stock Movements"
                aria-label="Stock Movements"
                onClick={() => navigate('/inventory/movements')}
              >
                <BellIcon />
              </button>
            )}

            <button
              type="button"
              className="topbar-icon-btn"
              title="Dashboard Overview"
              aria-label="Dashboard Overview"
              onClick={() => navigate('/')}
            >
              <HelpIcon />
            </button>

            <div style={{ position: 'relative' }}>
              <button
                type="button"
                className="user-pill-btn"
                aria-expanded={menuOpen}
                onClick={() => setMenuOpen((open) => !open)}
              >
                <span className="user-avatar">{getInitials(user?.displayName)}</span>
                <div style={{ display: 'flex', flexDirection: 'column', lineHeight: 1.2 }}>
                  <span style={{ fontWeight: 600, fontSize: 13, color: 'var(--color-text)' }}>
                    {user?.displayName ?? 'Account'}
                  </span>
                  <span style={{ fontSize: 11, color: 'var(--color-text-muted)' }}>
                    {user?.roles?.[0] ?? 'User'}
                  </span>
                </div>
                <ChevronDownIcon size={14} style={{ color: 'var(--color-text-muted)', marginLeft: 2 }} />
              </button>

              {menuOpen && (
                <div
                  className="card"
                  role="menu"
                  style={{
                    position: 'absolute',
                    right: 0,
                    top: 'calc(100% + 8px)',
                    minWidth: 230,
                    padding: 14,
                    zIndex: 50,
                    boxShadow: 'var(--shadow-elevated)'
                  }}
                >
                  <div style={{ fontWeight: 600 }}>{user?.displayName}</div>
                  <div style={{ fontSize: 12, color: 'var(--color-text-muted)', marginBottom: 8 }}>
                    {user?.email}
                  </div>
                  {user && user.roles.length > 0 && (
                    <div style={{ display: 'flex', gap: 4, flexWrap: 'wrap', marginBottom: 12 }}>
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
          </div>
        </header>

        <main className="main-content">
          <Outlet />
        </main>
      </div>

      {hasPermission('assistant.query') && assistantDrawerOpen && (
        <AssistantDrawer
          isOpen={assistantDrawerOpen}
          onClose={() => setAssistantDrawerOpen(false)}
        />
      )}
    </div>
  );
}
