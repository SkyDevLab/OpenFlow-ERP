import React from 'react';
import { Navigate, useLocation } from 'react-router-dom';
import { LoadingState } from '../components/LoadingState';
import { useAuth } from './useAuth';
import { usePermission } from './usePermission';

export interface ProtectedRouteProps {
  requiredPermission?: string;
  children: React.ReactNode;
}

export function ProtectedRoute({ requiredPermission, children }: ProtectedRouteProps) {
  const { isAuthenticated, isInitializing } = useAuth();
  const { hasPermission } = usePermission();
  const location = useLocation();

  if (isInitializing) {
    return <LoadingState label="Checking session..." />;
  }

  if (!isAuthenticated) {
    return <Navigate to="/login" state={{ from: location }} replace />;
  }

  if (requiredPermission && !hasPermission(requiredPermission)) {
    return <Navigate to="/forbidden" replace />;
  }

  return <>{children}</>;
}
