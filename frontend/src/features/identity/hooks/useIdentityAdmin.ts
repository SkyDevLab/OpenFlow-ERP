import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  activateUser,
  assignRolePermissions,
  assignUserRoles,
  createRole,
  createUser,
  deactivateUser,
  getPermissions,
  getRoles,
  getUserById,
  getUsers,
  updateRole,
  updateUser
} from '../../../api/identityAdminApi';
import {
  AssignRolePermissionsRequest,
  AssignUserRolesRequest,
  CreateRoleRequest,
  CreateUserRequest,
  UpdateRoleRequest,
  UpdateUserRequest
} from '../../../api/identityAdminTypes';

export const identityAdminKeys = {
  all: ['identity-admin'] as const,
  users: ['identity-admin', 'users'] as const,
  user: (id: string | null) => ['identity-admin', 'users', id] as const,
  roles: ['identity-admin', 'roles'] as const,
  permissions: (includeObsolete = false) =>
    ['identity-admin', 'permissions', includeObsolete] as const
};

export function useUsersQuery(enabled = true) {
  return useQuery({
    queryKey: identityAdminKeys.users,
    queryFn: ({ signal }) => getUsers(signal),
    enabled
  });
}

export function useUserDetailQuery(userId: string | null, enabled = true) {
  return useQuery({
    queryKey: identityAdminKeys.user(userId),
    queryFn: ({ signal }) => getUserById(userId!, signal),
    enabled: enabled && Boolean(userId)
  });
}

export function useCreateUserMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: CreateUserRequest) => createUser(request),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: identityAdminKeys.users });
    }
  });
}

export function useUpdateUserMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, request }: { id: string; request: UpdateUserRequest }) =>
      updateUser(id, request),
    onSuccess: (_data, variables) => {
      void queryClient.invalidateQueries({ queryKey: identityAdminKeys.users });
      void queryClient.invalidateQueries({ queryKey: identityAdminKeys.user(variables.id) });
    }
  });
}

export function useActivateUserMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => activateUser(id),
    onSuccess: (_data, id) => {
      void queryClient.invalidateQueries({ queryKey: identityAdminKeys.users });
      void queryClient.invalidateQueries({ queryKey: identityAdminKeys.user(id) });
    }
  });
}

export function useDeactivateUserMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => deactivateUser(id),
    onSuccess: (_data, id) => {
      void queryClient.invalidateQueries({ queryKey: identityAdminKeys.users });
      void queryClient.invalidateQueries({ queryKey: identityAdminKeys.user(id) });
    }
  });
}

export function useAssignUserRolesMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, request }: { id: string; request: AssignUserRolesRequest }) =>
      assignUserRoles(id, request),
    onSuccess: (_data, variables) => {
      void queryClient.invalidateQueries({ queryKey: identityAdminKeys.users });
      void queryClient.invalidateQueries({ queryKey: identityAdminKeys.user(variables.id) });
    }
  });
}

export function useRolesQuery(enabled = true) {
  return useQuery({
    queryKey: identityAdminKeys.roles,
    queryFn: ({ signal }) => getRoles(signal),
    enabled
  });
}

export function useCreateRoleMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: CreateRoleRequest) => createRole(request),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: identityAdminKeys.roles });
    }
  });
}

export function useUpdateRoleMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, request }: { id: string; request: UpdateRoleRequest }) =>
      updateRole(id, request),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: identityAdminKeys.roles });
    }
  });
}

export function useAssignRolePermissionsMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      id,
      request
    }: {
      id: string;
      request: AssignRolePermissionsRequest;
    }) => assignRolePermissions(id, request),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: identityAdminKeys.roles });
    }
  });
}

export function usePermissionsQuery(includeObsolete = false, enabled = true) {
  return useQuery({
    queryKey: identityAdminKeys.permissions(includeObsolete),
    queryFn: ({ signal }) => getPermissions(includeObsolete, signal),
    enabled
  });
}
