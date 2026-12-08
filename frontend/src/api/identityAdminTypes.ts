export interface UserSummaryDto {
  id: string;
  email: string;
  displayName: string;
  isActive: boolean;
  lastLoginAtUtc: string | null;
  createdAtUtc: string;
}

export interface CreateUserRequest {
  email: string;
  displayName: string;
  password: string;
  roleIds: string[] | null;
}

export interface UpdateUserRequest {
  displayName: string;
}

export interface AssignUserRolesRequest {
  roleIds: string[];
}

export interface RoleDto {
  id: string;
  name: string;
  description: string | null;
  isSystemRole: boolean;
  isActive: boolean;
  permissions: string[];
}

export interface CreateRoleRequest {
  name: string;
  description: string | null;
}

export interface UpdateRoleRequest {
  name: string;
  description: string | null;
}

export interface AssignRolePermissionsRequest {
  permissionCodes: string[];
}

export interface PermissionDto {
  id: string;
  code: string;
  moduleName: string;
  displayName: string;
  description: string;
  isObsolete: boolean;
}
