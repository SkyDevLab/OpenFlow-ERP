import { render, screen, within } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { describe, expect, it } from 'vitest';
import { AuthContext, AuthContextValue } from '../auth/AuthContext';
import { ErrorState } from '../components/ErrorState';
import { LoadingState } from '../components/LoadingState';
import { AppShell } from '../layouts/AppShell';

function makeAuth(permissions: string[]): AuthContextValue {
  return {
    user: {
      id: 'u1',
      email: 'clerk@example.com',
      displayName: 'Warehouse Clerk',
      isActive: true,
      roles: ['Clerk'],
      permissions
    },
    isAuthenticated: true,
    isInitializing: false,
    login: async () => {
      throw new Error('unused');
    },
    logout: async () => {},
    refreshUser: async () => {}
  };
}

describe('AppShell & Shared Components', () => {
  it('filters sidebar navigation links by user permissions', () => {
    render(
      <AuthContext.Provider value={makeAuth(['catalog.products.read', 'inventory.stock.read'])}>
        <MemoryRouter initialEntries={['/catalog/products']}>
          <Routes>
            <Route element={<AppShell />}>
              <Route path="/catalog/products" element={<div>Products Content</div>} />
            </Route>
          </Routes>
        </MemoryRouter>
      </AuthContext.Provider>
    );

    const sidebar = within(screen.getByLabelText('Primary navigation'));
    expect(sidebar.getByRole('link', { name: 'Dashboard' })).toBeInTheDocument();
    expect(sidebar.getByRole('link', { name: 'Products' })).toBeInTheDocument();
    expect(sidebar.getByRole('link', { name: 'Stock' })).toBeInTheDocument();
    expect(sidebar.getByRole('link', { name: 'Stock Movements' })).toBeInTheDocument();
    expect(sidebar.queryByRole('link', { name: 'Warehouses' })).not.toBeInTheDocument();
    expect(sidebar.queryByRole('link', { name: 'Categories' })).not.toBeInTheDocument();
  });

  it('renders LoadingState and ErrorState', () => {
    render(
      <>
        <LoadingState label="Loading inventory..." />
        <ErrorState message="Server unreachable" />
      </>
    );

    expect(screen.getByText('Loading inventory...')).toBeInTheDocument();
    expect(screen.getByRole('alert')).toHaveTextContent('Server unreachable');
  });
});
