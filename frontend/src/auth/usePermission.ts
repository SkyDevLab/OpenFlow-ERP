import { useCallback, useMemo } from 'react';
import { useAuth } from './useAuth';

/**
 * UI-level permission evaluation derived from the authenticated user's profile.
 * Note: Frontend permission checks are for UX only; backend authorization remains authoritative.
 */
export function usePermission() {
  const { user, isAuthenticated } = useAuth();

  const permissionSet = useMemo(
    () => new Set<string>(isAuthenticated && user ? user.permissions : []),
    [isAuthenticated, user]
  );

  const hasPermission = useCallback(
    (code: string) => permissionSet.has(code),
    [permissionSet]
  );

  const hasAnyPermission = useCallback(
    (codes: readonly string[]) => codes.some((code) => permissionSet.has(code)),
    [permissionSet]
  );

  const hasAllPermissions = useCallback(
    (codes: readonly string[]) => codes.every((code) => permissionSet.has(code)),
    [permissionSet]
  );

  return {
    permissions: permissionSet,
    hasPermission,
    hasAnyPermission,
    hasAllPermissions
  };
}
