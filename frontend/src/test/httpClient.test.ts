import { describe, expect, it, vi } from 'vitest';
import { HttpClient } from '../api/httpClient';
import { ApiError, AuthTokenResponse } from '../api/types';

function jsonResponse(status: number, body?: unknown): Response {
  return new Response(body !== undefined ? JSON.stringify(body) : null, {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

const sampleUser = {
  id: 'u-1',
  email: 'user@example.com',
  displayName: 'Test User',
  isActive: true,
  roles: ['Viewer'],
  permissions: ['inventory.products.read']
};

describe('HttpClient', () => {
  it('attaches in-memory Bearer token and credentials without touching browser storage', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(jsonResponse(200, { ok: true }));
    const client = new HttpClient({ baseUrl: 'http://localhost:5000', fetchImpl: fetchMock });
    client.setAccessToken('mem-token-1');

    const result = await client.request<{ ok: boolean }>('/api/v1/identity/me');
    expect(result.ok).toBe(true);
    expect(localStorage.length).toBe(0);
    expect(sessionStorage.length).toBe(0);

    const [, init] = fetchMock.mock.calls[0];
    expect(init?.credentials).toBe('include');
    expect((init?.headers as Record<string, string>)['Authorization']).toBe('Bearer mem-token-1');
  });

  it('deduplicates concurrent 401 refreshes (single-flight) and retries all requests once', async () => {
    let refreshCount = 0;
    const fetchMock = vi.fn<typeof fetch>(async (input, init) => {
      const url = String(input);
      if (url.endsWith('/api/v1/identity/auth/refresh')) {
        refreshCount++;
        const auth: AuthTokenResponse = {
          accessToken: 'new-token',
          expiresAtUtc: '2026-12-05T13:00:00Z',
          tokenType: 'Bearer',
          user: sampleUser
        };
        return jsonResponse(200, auth);
      }

      const authHeader = (init?.headers as Record<string, string>)['Authorization'];
      if (authHeader === 'Bearer expired-token') {
        return jsonResponse(401, { title: 'Unauthorized', status: 401 });
      }

      return jsonResponse(200, { path: url, token: authHeader });
    });

    const client = new HttpClient({ baseUrl: 'http://localhost:5000', fetchImpl: fetchMock });
    client.setAccessToken('expired-token');

    const results = await Promise.all([
      client.request<{ path: string; token: string }>('/api/inventory/products'),
      client.request<{ path: string; token: string }>('/api/inventory/categories'),
      client.request<{ path: string; token: string }>('/api/inventory/units')
    ]);

    expect(refreshCount).toBe(1);
    expect(client.getAccessToken()).toBe('new-token');
    results.forEach((r) => expect(r.token).toBe('Bearer new-token'));
  });

  it('does not refresh on 403 Forbidden and parses ProblemDetails', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(
      jsonResponse(403, { title: 'Forbidden', status: 403, detail: 'Missing permission inventory.products.manage' })
    );
    const client = new HttpClient({ baseUrl: 'http://localhost:5000', fetchImpl: fetchMock });
    client.setAccessToken('valid-token');

    await expect(client.request('/api/inventory/products', { method: 'POST' })).rejects.toMatchObject({
      name: 'ApiError',
      status: 403,
      detail: 'Missing permission inventory.products.manage'
    });
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it('prevents infinite refresh loops when retried request still returns 401', async () => {
    const fetchMock = vi.fn<typeof fetch>(async (input) => {
      if (String(input).endsWith('/auth/refresh')) {
        return jsonResponse(200, {
          accessToken: 'refreshed-but-rejected',
          expiresAtUtc: '2026-12-05T13:00:00Z',
          tokenType: 'Bearer',
          user: sampleUser
        });
      }
      return jsonResponse(401, { title: 'Unauthorized', status: 401 });
    });

    const client = new HttpClient({ baseUrl: 'http://localhost:5000', fetchImpl: fetchMock });
    client.setAccessToken('initial');

    await expect(client.request('/api/v1/identity/me')).rejects.toBeInstanceOf(ApiError);
    // 1 initial 401 + 1 refresh + 1 retry 401 = 3 calls total
    expect(fetchMock).toHaveBeenCalledTimes(3);
  });
});
