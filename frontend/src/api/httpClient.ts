import { ApiError, AuthTokenResponse, ProblemDetails } from './types';

export interface HttpClientOptions {
  baseUrl?: string;
  fetchImpl?: typeof fetch;
  onSessionRefreshed?: (auth: AuthTokenResponse) => void;
  onSessionExpired?: () => void;
}

export interface RequestConfig extends Omit<RequestInit, 'headers'> {
  headers?: Record<string, string>;
  skipAuth?: boolean;
  skipAuthRefresh?: boolean;
}

export function resolveApiBaseUrl(): string {
  const configured = import.meta.env.VITE_API_BASE_URL as string | undefined;
  return (configured && configured.trim() ? configured.trim() : 'http://localhost:5000').replace(/\/+$/, '');
}

export class HttpClient {
  private readonly baseUrl: string;
  private readonly fetchImpl: typeof fetch;
  private accessToken: string | null = null;
  private inFlightRefresh: Promise<AuthTokenResponse | null> | null = null;
  private onSessionRefreshed?: (auth: AuthTokenResponse) => void;
  private onSessionExpired?: () => void;

  constructor(options: HttpClientOptions = {}) {
    this.baseUrl = (options.baseUrl ?? resolveApiBaseUrl()).replace(/\/+$/, '');
    this.fetchImpl = options.fetchImpl ?? ((input, init) => fetch(input, init));
    this.onSessionRefreshed = options.onSessionRefreshed;
    this.onSessionExpired = options.onSessionExpired;
  }

  public setCallbacks(callbacks: {
    onSessionRefreshed?: (auth: AuthTokenResponse) => void;
    onSessionExpired?: () => void;
  }): void {
    this.onSessionRefreshed = callbacks.onSessionRefreshed;
    this.onSessionExpired = callbacks.onSessionExpired;
  }

  public setAccessToken(token: string | null): void {
    this.accessToken = token;
  }

  public getAccessToken(): string | null {
    return this.accessToken;
  }

  public async request<T>(path: string, config: RequestConfig = {}): Promise<T> {
    return this.executeRequest<T>(path, config, false);
  }

  public async refreshSession(signal?: AbortSignal): Promise<AuthTokenResponse | null> {
    if (this.inFlightRefresh) {
      return this.inFlightRefresh;
    }

    this.inFlightRefresh = (async () => {
      try {
        const auth = await this.executeRequest<AuthTokenResponse>(
          '/api/v1/identity/auth/refresh',
          {
            method: 'POST',
            skipAuth: true,
            skipAuthRefresh: true,
            signal
          },
          true
        );

        this.accessToken = auth.accessToken;
        this.onSessionRefreshed?.(auth);
        return auth;
      } catch (error) {
        if (error instanceof DOMException && error.name === 'AbortError') {
          throw error;
        }
        this.accessToken = null;
        this.onSessionExpired?.();
        return null;
      } finally {
        this.inFlightRefresh = null;
      }
    })();

    return this.inFlightRefresh;
  }

  private async executeRequest<T>(
    path: string,
    config: RequestConfig,
    isRetry: boolean
  ): Promise<T> {
    const { headers: customHeaders, skipAuth, skipAuthRefresh, body, ...rest } = config;
    const headers: Record<string, string> = {
      Accept: 'application/json',
      ...customHeaders
    };

    if (body !== undefined && !headers['Content-Type']) {
      headers['Content-Type'] = 'application/json';
    }

    if (!skipAuth && this.accessToken) {
      headers['Authorization'] = `Bearer ${this.accessToken}`;
    }

    const response = await this.fetchImpl(`${this.baseUrl}${path}`, {
      ...rest,
      body,
      headers,
      credentials: 'include'
    });

    if (response.status === 401 && !isRetry && !skipAuthRefresh && !skipAuth) {
      const refreshed = await this.refreshSession(config.signal ?? undefined);
      if (refreshed) {
        return this.executeRequest<T>(path, config, true);
      }
    }

    if (!response.ok) {
      throw await this.parseError(response);
    }

    if (response.status === 204) {
      return undefined as T;
    }

    const text = await response.text();
    return text ? (JSON.parse(text) as T) : (undefined as T);
  }

  private async parseError(response: Response): Promise<ApiError> {
    let problem: ProblemDetails | undefined;
    try {
      const text = await response.text();
      if (text) {
        problem = JSON.parse(text) as ProblemDetails;
      }
    } catch {
      // Ignore non-JSON error bodies.
    }

    return new ApiError(
      response.status,
      problem?.title || response.statusText || 'Request failed',
      problem?.detail,
      problem
    );
  }
}

export const httpClient = new HttpClient();
