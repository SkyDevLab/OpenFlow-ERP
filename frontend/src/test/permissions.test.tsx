import { render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { describe, expect, it } from 'vitest';
import { AuthContext, AuthContextValue } from '../auth/AuthContext';
import { PermissionGate } from '../auth/PermissionGate';
import { ProtectedRoute } from '../auth/ProtectedRoute';
import { usePermission } from '../auth/usePermission';

function makeAuthValue(permissions: string[], isAuthenticated = true): AuthContextValue {
  return {
    user: isAuthenticated
      ? {
          id: 'u1',
          email: 'u1@example.com',
          displayName: 'User One',
          isActive: true,
          roles: ['Clerk'],
          permissions
        }
      : null,
    isAuthenticated,
    isInitializing: false,
    login: async () => {
      throw new Error('not used');
    },
    logout: async () => {},
    refreshUser: async () => {}
  };
}

function PermissionProbe() {
  const { hasPermission, hasAnyPermission, hasAllPermissions } = usePermission();
  return (
    <div>
      <span data-testid="read">{String(hasPermission('inventory.products.read'))}</span>
      <span data-testid="any">{String(hasAnyPermission(['inventory.stock.issue', 'inventory.products.read']))}</span>
      <span data-testid="all">{String(hasAllPermissions(['inventory.products.read', 'inventory.products.manage']))}</span>
      <PermissionGate permission="inventory.products.read" fallback={<span>denied</span>}>
        <span>allowed-read</span>
      </PermissionGate>
      <PermissionGate permission="inventory.products.manage" fallback={<span>denied-manage</span>}>
        <span>allowed-manage</span>
      </PermissionGate>
    </div>
  );
}

describe('Permissions & ProtectedRoute', () => {
  it('evaluates permissions via usePermission and PermissionGate', () => {
    render(
      <AuthContext.Provider value={makeAuthValue(['inventory.products.read'])}>
        <PermissionProbe />
      </AuthContext.Provider>
    );

    expect(screen.getByTestId('read')).toHaveTextContent('true');
    expect(screen.getByTestId('any')).toHaveTextContent('true');
    expect(screen.getByTestId('all')).toHaveTextContent('false');
    expect(screen.getByText('allowed-read')).toBeInTheDocument();
    expect(screen.getByText('denied-manage')).toBeInTheDocument();
    expect(screen.queryByText('allowed-manage')).not.toBeInTheDocument();
  });

  it('redirects unauthenticated users to /login and unauthorized users to /forbidden', () => {
    render(
      <AuthContext.Provider value={makeAuthValue([], false)}>
        <MemoryRouter initialEntries={['/inventory/products']}>
          <Routes>
            <Route path="/login" element={<div>Login View</div>} />
            <Route
              path="/inventory/products"
              element={
                <ProtectedRoute requiredPermission="inventory.products.read">
                  <div>Products View</div>
                </ProtectedRoute>
              }
            />
          </Routes>
        </MemoryRouter>
      </AuthContext.Provider>
    );
    expect(screen.getByText('Login View')).toBeInTheDocument();

    render(
      <AuthContext.Provider value={makeAuthValue(['inventory.categories.read'], true)}>
        <MemoryRouter initialEntries={['/inventory/products']}>
          <Routes>
            <Route path="/forbidden" element={<div>Forbidden View</div>} />
            <Route
              path="/inventory/products"
              element={
                <ProtectedRoute requiredPermission="inventory.products.read">
                  <div>Products View</div>
                </ProtectedRoute>
              }
            />
          </Routes>
        </MemoryRouter>
      </AuthContext.Provider>
    );
    expect(screen.getByText('Forbidden View')).toBeInTheDocument();
  });
});
