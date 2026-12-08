import React, { createContext, useCallback, useEffect, useMemo, useState } from 'react';
import { HttpClient, httpClient } from '../api/httpClient';
import { createIdentityApi } from '../api/identityApi';
import { AuthTokenResponse, LoginRequest, UserProfileDto } from '../api/types';

export interface AuthContextValue {
  user: UserProfileDto | null;
  isAuthenticated: boolean;
  isInitializing: boolean;
  login: (request: LoginRequest) => Promise<UserProfileDto>;
  logout: () => Promise<void>;
  refreshUser: () => Promise<void>;
}

export const AuthContext = createContext<AuthContextValue | undefined>(undefined);

export interface AuthProviderProps {
  children: React.ReactNode;
  client?: HttpClient;
  skipInitialRefresh?: boolean;
}

export function AuthProvider({
  children,
  client = httpClient,
  skipInitialRefresh = false
}: AuthProviderProps) {
  const api = useMemo(() => createIdentityApi(client), [client]);
  const [user, setUser] = useState<UserProfileDto | null>(null);
  const [isInitializing, setIsInitializing] = useState<boolean>(!skipInitialRefresh);

  useEffect(() => {
    client.setCallbacks({
      onSessionRefreshed: (auth: AuthTokenResponse) => {
        setUser(auth.user);
      },
      onSessionExpired: () => {
        setUser(null);
      }
    });

    return () => {
      client.setCallbacks({});
    };
  }, [client]);

  useEffect(() => {
    if (skipInitialRefresh) {
      return;
    }

    const controller = new AbortController();

    (async () => {
      try {
        const refreshed = await api.refresh(controller.signal);
        if (refreshed) {
          client.setAccessToken(refreshed.accessToken);
          setUser(refreshed.user);
        } else {
          client.setAccessToken(null);
          setUser(null);
        }
      } catch (error) {
        if (!(error instanceof DOMException && error.name === 'AbortError')) {
          client.setAccessToken(null);
          setUser(null);
        }
      } finally {
        if (!controller.signal.aborted) {
          setIsInitializing(false);
        }
      }
    })();

    return () => {
      controller.abort();
    };
  }, [api, client, skipInitialRefresh]);

  const login = useCallback(
    async (request: LoginRequest): Promise<UserProfileDto> => {
      const auth = await api.login(request);
      client.setAccessToken(auth.accessToken);
      setUser(auth.user);
      return auth.user;
    },
    [api, client]
  );

  const logout = useCallback(async () => {
    try {
      if (client.getAccessToken()) {
        await api.logout();
      }
    } finally {
      client.setAccessToken(null);
      setUser(null);
    }
  }, [api, client]);

  const refreshUser = useCallback(async () => {
    const profile = await api.getMe();
    setUser(profile);
  }, [api]);

  const value = useMemo<AuthContextValue>(
    () => ({
      user,
      isAuthenticated: user !== null && user.isActive,
      isInitializing,
      login,
      logout,
      refreshUser
    }),
    [user, isInitializing, login, logout, refreshUser]
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}
