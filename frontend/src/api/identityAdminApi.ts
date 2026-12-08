import { httpClient } from './httpClient';
import {
  AssignRolePermissionsRequest,
  AssignUserRolesRequest,
  CreateRoleRequest,
  CreateUserRequest,
  PermissionDto,
  RoleDto,
  UpdateRoleRequest,
  UpdateUserRequest,
  UserSummaryDto
} from './identityAdminTypes';
import { UserProfileDto } from './types';

export function getUsers(signal?: AbortSignal): Promise<UserSummaryDto[]> {
  return httpClient.request<UserSummaryDto[]>('/api/v1/identity/users', { signal });
}

export function getUserById(id: string, signal?: AbortSignal): Promise<UserProfileDto> {
  return httpClient.request<UserProfileDto>(
    `/api/v1/identity/users/${encodeURIComponent(id)}`,
    { signal }
  );
}

export function createUser(request: CreateUserRequest): Promise<UserSummaryDto> {
  return httpClient.request<UserSummaryDto>('/api/v1/identity/users', {
    method: 'POST',
    body: JSON.stringify(request)
  });
}

export function updateUser(id: string, request: UpdateUserRequest): Promise<UserSummaryDto> {
  return httpClient.request<UserSummaryDto>(
    `/api/v1/identity/users/${encodeURIComponent(id)}`,
    {
      method: 'PUT',
      body: JSON.stringify(request)
    }
  );
}

export function activateUser(id: string): Promise<void> {
  return httpClient.request<void>(
    `/api/v1/identity/users/${encodeURIComponent(id)}/activate`,
    { method: 'POST' }
  );
}

export function deactivateUser(id: string): Promise<void> {
  return httpClient.request<void>(
    `/api/v1/identity/users/${encodeURIComponent(id)}/deactivate`,
    { method: 'POST' }
  );
}

export function assignUserRoles(id: string, request: AssignUserRolesRequest): Promise<void> {
  return httpClient.request<void>(
    `/api/v1/identity/users/${encodeURIComponent(id)}/roles`,
    {
      method: 'PUT',
      body: JSON.stringify(request)
    }
  );
}

export function getRoles(signal?: AbortSignal): Promise<RoleDto[]> {
  return httpClient.request<RoleDto[]>('/api/v1/identity/roles', { signal });
}

export function createRole(request: CreateRoleRequest): Promise<RoleDto> {
  return httpClient.request<RoleDto>('/api/v1/identity/roles', {
    method: 'POST',
    body: JSON.stringify(request)
  });
}

export function updateRole(id: string, request: UpdateRoleRequest): Promise<RoleDto> {
  return httpClient.request<RoleDto>(
    `/api/v1/identity/roles/${encodeURIComponent(id)}`,
    {
      method: 'PUT',
      body: JSON.stringify(request)
    }
  );
}

export function assignRolePermissions(
  id: string,
  request: AssignRolePermissionsRequest
): Promise<void> {
  return httpClient.request<void>(
    `/api/v1/identity/roles/${encodeURIComponent(id)}/permissions`,
    {
      method: 'PUT',
      body: JSON.stringify(request)
    }
  );
}

export function getPermissions(
  includeObsolete = false,
  signal?: AbortSignal
): Promise<PermissionDto[]> {
  return httpClient.request<PermissionDto[]>(
    `/api/v1/identity/permissions?includeObsolete=${includeObsolete}`,
    { signal }
  );
}
