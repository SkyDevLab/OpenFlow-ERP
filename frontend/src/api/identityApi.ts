import { HttpClient, httpClient } from './httpClient';
import { AuthTokenResponse, LoginRequest, UserProfileDto } from './types';

export function createIdentityApi(client: HttpClient = httpClient) {
  return {
    login(request: LoginRequest, signal?: AbortSignal): Promise<AuthTokenResponse> {
      return client.request<AuthTokenResponse>('/api/v1/identity/auth/login', {
        method: 'POST',
        body: JSON.stringify(request),
        skipAuth: true,
        skipAuthRefresh: true,
        signal
      });
    },

    refresh(signal?: AbortSignal): Promise<AuthTokenResponse | null> {
      return client.refreshSession(signal);
    },

    logout(signal?: AbortSignal): Promise<void> {
      return client.request<void>('/api/v1/identity/auth/logout', {
        method: 'POST',
        skipAuthRefresh: true,
        signal
      });
    },

    getMe(signal?: AbortSignal): Promise<UserProfileDto> {
      return client.request<UserProfileDto>('/api/v1/identity/me', {
        method: 'GET',
        signal
      });
    }
  };
}

export const identityApi = createIdentityApi(httpClient);
