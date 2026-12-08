import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { HttpClient } from '../api/httpClient';
import { AuthProvider } from '../auth/AuthContext';
import { useAuth } from '../auth/useAuth';

function jsonResponse(status: number, body?: unknown): Response {
  return new Response(body !== undefined ? JSON.stringify(body) : null, {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

function AuthConsumer() {
  const { user, isAuthenticated, isInitializing, login, logout } = useAuth();
  if (isInitializing) {
    return <div>initializing</div>;
  }
  return (
    <div>
      <div data-testid="status">{isAuthenticated ? `auth:${user?.email}` : 'anon'}</div>
      <button type="button" onClick={() => login({ email: 'a@b.com', password: 'Secret!Password1' })}>
        Login
      </button>
      <button type="button" onClick={() => logout()}>
        Logout
      </button>
    </div>
  );
}

describe('AuthProvider', () => {
  it('restores session via silent refresh on mount and clears on logout', async () => {
    const fetchMock = vi.fn<typeof fetch>(async (input) => {
      if (String(input).endsWith('/auth/refresh')) {
        return jsonResponse(200, {
          accessToken: 'jwt-restored',
          expiresAtUtc: '2026-12-05T13:00:00Z',
          tokenType: 'Bearer',
          user: {
            id: '1',
            email: 'restored@example.com',
            displayName: 'Restored',
            isActive: true,
            roles: ['Admin'],
            permissions: ['inventory.products.read']
          }
        });
      }
      if (String(input).endsWith('/auth/logout')) {
        return jsonResponse(204);
      }
      return jsonResponse(404);
    });

    const client = new HttpClient({ baseUrl: 'http://localhost:5000', fetchImpl: fetchMock });
    const user = userEvent.setup();

    render(
      <AuthProvider client={client}>
        <AuthConsumer />
      </AuthProvider>
    );

    await waitFor(() => {
      expect(screen.getByTestId('status')).toHaveTextContent('auth:restored@example.com');
    });
    expect(client.getAccessToken()).toBe('jwt-restored');

    await user.click(screen.getByRole('button', { name: 'Logout' }));
    await waitFor(() => {
      expect(screen.getByTestId('status')).toHaveTextContent('anon');
    });
    expect(client.getAccessToken()).toBeNull();
  });
});
