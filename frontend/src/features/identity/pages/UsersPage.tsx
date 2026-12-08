import React, { useEffect, useMemo, useState } from 'react';
import { PermissionGate } from '../../../auth/PermissionGate';
import { usePermission } from '../../../auth/usePermission';
import { UserSummaryDto } from '../../../api/identityAdminTypes';
import { ConfirmBanner } from '../../../components/ConfirmBanner';
import { EmptyState } from '../../../components/EmptyState';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import {
  useActivateUserMutation,
  useAssignUserRolesMutation,
  useCreateUserMutation,
  useDeactivateUserMutation,
  useRolesQuery,
  useUpdateUserMutation,
  useUserDetailQuery,
  useUsersQuery
} from '../hooks/useIdentityAdmin';

type ActiveFilter = 'all' | 'active' | 'inactive';

function formatDateTime(value: string | null): string {
  if (!value) {
    return 'Never';
  }
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? value : date.toLocaleString();
}

function getErrorMessage(error: unknown): string {
  return error instanceof Error ? error.message : 'An unexpected error occurred.';
}

export function UsersPage() {
  const { hasPermission } = usePermission();
  const canReadRoles = hasPermission('identity.roles.read');

  const usersQuery = useUsersQuery();
  const rolesQuery = useRolesQuery(canReadRoles);

  const createUserMutation = useCreateUserMutation();
  const updateUserMutation = useUpdateUserMutation();
  const activateUserMutation = useActivateUserMutation();
  const deactivateUserMutation = useDeactivateUserMutation();
  const assignRolesMutation = useAssignUserRolesMutation();

  const [search, setSearch] = useState('');
  const [activeFilter, setActiveFilter] = useState<ActiveFilter>('all');
  const [banner, setBanner] = useState<{ title: string; message?: string } | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  // Create user form state
  const [showCreateForm, setShowCreateForm] = useState(false);
  const [createEmail, setCreateEmail] = useState('');
  const [createDisplayName, setCreateDisplayName] = useState('');
  const [createPassword, setCreatePassword] = useState('');
  const [createRoleIds, setCreateRoleIds] = useState<string[]>([]);

  // Edit user displayName state
  const [editingUser, setEditingUser] = useState<UserSummaryDto | null>(null);
  const [editDisplayName, setEditDisplayName] = useState('');

  // Assign roles panel state
  const [assigningUser, setAssigningUser] = useState<UserSummaryDto | null>(null);
  const [assignedRoleIds, setAssignedRoleIds] = useState<string[]>([]);
  const userDetailQuery = useUserDetailQuery(assigningUser?.id ?? null, Boolean(assigningUser));

  const activeRoles = useMemo(
    () => (rolesQuery.data ?? []).filter((role) => role.isActive),
    [rolesQuery.data]
  );

  useEffect(() => {
    if (!assigningUser || !userDetailQuery.data) {
      return;
    }
    const currentRoleNames = new Set(userDetailQuery.data.roles);
    const matchingIds = activeRoles
      .filter((role) => currentRoleNames.has(role.name))
      .map((role) => role.id);
    setAssignedRoleIds(matchingIds);
  }, [assigningUser, userDetailQuery.data, activeRoles]);

  const filteredUsers = useMemo(() => {
    const users = usersQuery.data ?? [];
    const term = search.trim().toLowerCase();
    return users.filter((user) => {
      if (activeFilter === 'active' && !user.isActive) {
        return false;
      }
      if (activeFilter === 'inactive' && user.isActive) {
        return false;
      }
      if (!term) {
        return true;
      }
      return (
        user.email.toLowerCase().includes(term) ||
        user.displayName.toLowerCase().includes(term)
      );
    });
  }, [usersQuery.data, search, activeFilter]);

  const toggleRoleInList = (roleId: string, list: string[], setter: (next: string[]) => void) => {
    if (list.includes(roleId)) {
      setter(list.filter((id) => id !== roleId));
    } else {
      setter([...list, roleId]);
    }
  };

  const handleCreateSubmit = async (event: React.FormEvent) => {
    event.preventDefault();
    setActionError(null);
    setBanner(null);

    try {
      const created = await createUserMutation.mutateAsync({
        email: createEmail.trim(),
        displayName: createDisplayName.trim(),
        password: createPassword,
        roleIds: createRoleIds.length > 0 ? createRoleIds : null
      });
      setBanner({
        title: 'User created',
        message: `${created.displayName} (${created.email}) has been created.`
      });
      setCreateEmail('');
      setCreateDisplayName('');
      setCreatePassword('');
      setCreateRoleIds([]);
      setShowCreateForm(false);
    } catch (error) {
      setActionError(getErrorMessage(error));
    }
  };

  const startEditUser = (user: UserSummaryDto) => {
    setActionError(null);
    setEditingUser(user);
    setEditDisplayName(user.displayName);
  };

  const handleEditSubmit = async (event: React.FormEvent) => {
    event.preventDefault();
    if (!editingUser) {
      return;
    }
    setActionError(null);
    setBanner(null);

    try {
      const updated = await updateUserMutation.mutateAsync({
        id: editingUser.id,
        request: { displayName: editDisplayName.trim() }
      });
      setBanner({
        title: 'User updated',
        message: `Display name updated to "${updated.displayName}".`
      });
      setEditingUser(null);
      setEditDisplayName('');
    } catch (error) {
      setActionError(getErrorMessage(error));
    }
  };

  const handleToggleActive = async (user: UserSummaryDto) => {
    setActionError(null);
    setBanner(null);

    try {
      if (user.isActive) {
        await deactivateUserMutation.mutateAsync(user.id);
        setBanner({
          title: 'User deactivated',
          message: `${user.email} has been deactivated.`
        });
      } else {
        await activateUserMutation.mutateAsync(user.id);
        setBanner({
          title: 'User activated',
          message: `${user.email} has been activated.`
        });
      }
    } catch (error) {
      setActionError(getErrorMessage(error));
    }
  };

  const startAssignRoles = (user: UserSummaryDto) => {
    setActionError(null);
    setAssigningUser(user);
    setAssignedRoleIds([]);
  };

  const handleAssignRolesSubmit = async (event: React.FormEvent) => {
    event.preventDefault();
    if (!assigningUser) {
      return;
    }
    setActionError(null);
    setBanner(null);

    try {
      await assignRolesMutation.mutateAsync({
        id: assigningUser.id,
        request: { roleIds: assignedRoleIds }
      });
      setBanner({
        title: 'Roles updated',
        message: `Updated role assignments for ${assigningUser.email}.`
      });
      setAssigningUser(null);
    } catch (error) {
      setActionError(getErrorMessage(error));
    }
  };

  const isStatusPending =
    activateUserMutation.isPending || deactivateUserMutation.isPending;

  return (
    <div>
      <PageHeader
        title="Users"
        subtitle="Manage user accounts, activation status, and role assignments."
        actions={
          <PermissionGate permission="identity.users.manage">
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => {
                setActionError(null);
                setShowCreateForm((prev) => !prev);
              }}
            >
              {showCreateForm ? 'Close Create Form' : 'Create User'}
            </button>
          </PermissionGate>
        }
      />

      <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
        {banner && (
          <ConfirmBanner
            title={banner.title}
            message={banner.message}
            onDismiss={() => setBanner(null)}
          />
        )}

        {actionError && (
          <div className="alert-error" role="alert">
            {actionError}
          </div>
        )}

        <PermissionGate permission="identity.users.manage">
          {showCreateForm && (
            <div className="card">
              <h2 style={{ margin: '0 0 12px', fontSize: 16, fontWeight: 600 }}>
                Create User
              </h2>
              <form
                onSubmit={handleCreateSubmit}
                style={{ display: 'flex', flexDirection: 'column', gap: 12 }}
              >
                <div
                  style={{
                    display: 'grid',
                    gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))',
                    gap: 12
                  }}
                >
                  <label style={{ display: 'flex', flexDirection: 'column', gap: 4 }}>
                    <span style={{ fontWeight: 500 }}>Email</span>
                    <input
                      type="email"
                      required
                      value={createEmail}
                      onChange={(e) => setCreateEmail(e.target.value)}
                      placeholder="user@company.com"
                      style={{
                        padding: '8px 10px',
                        borderRadius: 'var(--radius-sm)',
                        border: '1px solid var(--color-border)'
                      }}
                    />
                  </label>

                  <label style={{ display: 'flex', flexDirection: 'column', gap: 4 }}>
                    <span style={{ fontWeight: 500 }}>Display Name</span>
                    <input
                      type="text"
                      required
                      value={createDisplayName}
                      onChange={(e) => setCreateDisplayName(e.target.value)}
                      placeholder="Full Name"
                      style={{
                        padding: '8px 10px',
                        borderRadius: 'var(--radius-sm)',
                        border: '1px solid var(--color-border)'
                      }}
                    />
                  </label>

                  <label style={{ display: 'flex', flexDirection: 'column', gap: 4 }}>
                    <span style={{ fontWeight: 500 }}>Password</span>
                    <input
                      type="password"
                      required
                      value={createPassword}
                      onChange={(e) => setCreatePassword(e.target.value)}
                      placeholder="Strong password"
                      style={{
                        padding: '8px 10px',
                        borderRadius: 'var(--radius-sm)',
                        border: '1px solid var(--color-border)'
                      }}
                    />
                  </label>
                </div>

                {canReadRoles && (
                  <div>
                    <div style={{ fontWeight: 500, marginBottom: 6 }}>Initial Roles</div>
                    {rolesQuery.isLoading ? (
                      <span style={{ color: 'var(--color-text-muted)' }}>Loading roles...</span>
                    ) : activeRoles.length === 0 ? (
                      <span style={{ color: 'var(--color-text-muted)' }}>No active roles available.</span>
                    ) : (
                      <div style={{ display: 'flex', flexWrap: 'wrap', gap: 12 }}>
                        {activeRoles.map((role) => (
                          <label
                            key={role.id}
                            style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}
                          >
                            <input
                              type="checkbox"
                              checked={createRoleIds.includes(role.id)}
                              onChange={() =>
                                toggleRoleInList(role.id, createRoleIds, setCreateRoleIds)
                              }
                            />
                            <span>{role.name}</span>
                          </label>
                        ))}
                      </div>
                    )}
                  </div>
                )}

                <div style={{ display: 'flex', gap: 8 }}>
                  <button
                    type="submit"
                    className="btn btn-primary"
                    disabled={createUserMutation.isPending}
                  >
                    {createUserMutation.isPending ? 'Creating...' : 'Create User'}
                  </button>
                  <button
                    type="button"
                    className="btn"
                    onClick={() => setShowCreateForm(false)}
                  >
                    Cancel
                  </button>
                </div>
              </form>
            </div>
          )}
        </PermissionGate>

        <PermissionGate permission="identity.users.manage">
          {editingUser && (
            <div className="card">
              <h2 style={{ margin: '0 0 12px', fontSize: 16, fontWeight: 600 }}>
                Edit User · {editingUser.email}
              </h2>
              <form
                onSubmit={handleEditSubmit}
                style={{ display: 'flex', alignItems: 'flex-end', gap: 12, flexWrap: 'wrap' }}
              >
                <label style={{ display: 'flex', flexDirection: 'column', gap: 4, minWidth: 260 }}>
                  <span style={{ fontWeight: 500 }}>Display Name</span>
                  <input
                    type="text"
                    required
                    value={editDisplayName}
                    onChange={(e) => setEditDisplayName(e.target.value)}
                    style={{
                      padding: '8px 10px',
                      borderRadius: 'var(--radius-sm)',
                      border: '1px solid var(--color-border)'
                    }}
                  />
                </label>
                <div style={{ display: 'flex', gap: 8 }}>
                  <button
                    type="submit"
                    className="btn btn-primary"
                    disabled={updateUserMutation.isPending}
                  >
                    {updateUserMutation.isPending ? 'Saving...' : 'Save Changes'}
                  </button>
                  <button
                    type="button"
                    className="btn"
                    onClick={() => setEditingUser(null)}
                  >
                    Cancel
                  </button>
                </div>
              </form>
            </div>
          )}
        </PermissionGate>

        <PermissionGate permission="identity.roles.assign">
          {assigningUser && (
            <div className="card">
              <h2 style={{ margin: '0 0 8px', fontSize: 16, fontWeight: 600 }}>
                Assign Roles · {assigningUser.displayName} ({assigningUser.email})
              </h2>
              {userDetailQuery.isLoading || rolesQuery.isLoading ? (
                <div style={{ color: 'var(--color-text-muted)' }}>
                  Loading user role assignments...
                </div>
              ) : userDetailQuery.isError ? (
                <ErrorState
                  message={getErrorMessage(userDetailQuery.error)}
                  onRetry={() => void userDetailQuery.refetch()}
                />
              ) : rolesQuery.isError ? (
                <ErrorState
                  message={getErrorMessage(rolesQuery.error)}
                  onRetry={() => void rolesQuery.refetch()}
                />
              ) : (
                <form
                  onSubmit={handleAssignRolesSubmit}
                  style={{ display: 'flex', flexDirection: 'column', gap: 12, marginTop: 8 }}
                >
                  {activeRoles.length === 0 ? (
                    <span style={{ color: 'var(--color-text-muted)' }}>
                      No active roles available.
                    </span>
                  ) : (
                    <div style={{ display: 'flex', flexWrap: 'wrap', gap: 12 }}>
                      {activeRoles.map((role) => (
                        <label
                          key={role.id}
                          style={{
                            display: 'inline-flex',
                            alignItems: 'center',
                            gap: 6,
                            padding: '6px 10px',
                            border: '1px solid var(--color-border)',
                            borderRadius: 'var(--radius-sm)'
                          }}
                        >
                          <input
                            type="checkbox"
                            checked={assignedRoleIds.includes(role.id)}
                            onChange={() =>
                              toggleRoleInList(role.id, assignedRoleIds, setAssignedRoleIds)
                            }
                          />
                          <span>{role.name}</span>
                        </label>
                      ))}
                    </div>
                  )}
                  <div style={{ display: 'flex', gap: 8 }}>
                    <button
                      type="submit"
                      className="btn btn-primary"
                      disabled={assignRolesMutation.isPending}
                    >
                      {assignRolesMutation.isPending ? 'Saving Roles...' : 'Save Roles'}
                    </button>
                    <button
                      type="button"
                      className="btn"
                      onClick={() => setAssigningUser(null)}
                    >
                      Cancel
                    </button>
                  </div>
                </form>
              )}
            </div>
          )}
        </PermissionGate>

        <div className="card">
          <div
            style={{
              display: 'flex',
              justifyContent: 'space-between',
              alignItems: 'center',
              gap: 12,
              flexWrap: 'wrap',
              marginBottom: 16
            }}
          >
            <input
              type="search"
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              placeholder="Search by email or display name..."
              aria-label="Search users"
              style={{
                padding: '8px 10px',
                borderRadius: 'var(--radius-sm)',
                border: '1px solid var(--color-border)',
                minWidth: 260,
                flex: '1 1 260px',
                maxWidth: 400
              }}
            />

            <div style={{ display: 'flex', gap: 6 }}>
              {(['all', 'active', 'inactive'] as const).map((status) => (
                <button
                  key={status}
                  type="button"
                  className={`btn${activeFilter === status ? ' btn-primary' : ''}`}
                  onClick={() => setActiveFilter(status)}
                >
                  {status === 'all' ? 'All' : status === 'active' ? 'Active' : 'Inactive'}
                </button>
              ))}
            </div>
          </div>

          {usersQuery.isLoading ? (
            <LoadingState label="Loading users..." />
          ) : usersQuery.isError ? (
            <ErrorState
              message={getErrorMessage(usersQuery.error)}
              onRetry={() => void usersQuery.refetch()}
            />
          ) : filteredUsers.length === 0 ? (
            <EmptyState
              title="No users found"
              description={
                search || activeFilter !== 'all'
                  ? 'Try adjusting your search or status filter.'
                  : 'Create a user to get started.'
              }
            />
          ) : (
            <div style={{ overflowX: 'auto' }}>
              <table style={{ width: '100%', borderCollapse: 'collapse', textAlign: 'left' }}>
                <thead>
                  <tr style={{ borderBottom: '1px solid var(--color-border)' }}>
                    <th style={{ padding: '10px 8px' }}>Email</th>
                    <th style={{ padding: '10px 8px' }}>Display Name</th>
                    <th style={{ padding: '10px 8px' }}>Status</th>
                    <th style={{ padding: '10px 8px' }}>Last Login</th>
                    <th style={{ padding: '10px 8px' }}>Created</th>
                    <th style={{ padding: '10px 8px' }}>Actions</th>
                  </tr>
                </thead>
                <tbody>
                  {filteredUsers.map((user) => (
                    <tr
                      key={user.id}
                      style={{ borderBottom: '1px solid var(--color-border)' }}
                    >
                      <td style={{ padding: '10px 8px', fontWeight: 500 }}>{user.email}</td>
                      <td style={{ padding: '10px 8px' }}>{user.displayName}</td>
                      <td style={{ padding: '10px 8px' }}>
                        <span
                          className="badge"
                          style={{
                            background: user.isActive
                              ? 'var(--color-success-soft)'
                              : 'var(--color-surface-muted)',
                            color: user.isActive
                              ? 'var(--color-success)'
                              : 'var(--color-text-muted)'
                          }}
                        >
                          {user.isActive ? 'Active' : 'Inactive'}
                        </span>
                      </td>
                      <td style={{ padding: '10px 8px', color: 'var(--color-text-muted)' }}>
                        {formatDateTime(user.lastLoginAtUtc)}
                      </td>
                      <td style={{ padding: '10px 8px', color: 'var(--color-text-muted)' }}>
                        {formatDateTime(user.createdAtUtc)}
                      </td>
                      <td style={{ padding: '10px 8px' }}>
                        <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
                          <PermissionGate permission="identity.users.manage">
                            <button
                              type="button"
                              className="btn"
                              onClick={() => startEditUser(user)}
                            >
                              Edit
                            </button>
                            <button
                              type="button"
                              className="btn"
                              disabled={isStatusPending}
                              onClick={() => void handleToggleActive(user)}
                            >
                              {user.isActive ? 'Deactivate' : 'Activate'}
                            </button>
                          </PermissionGate>
                          <PermissionGate permission="identity.roles.assign">
                            <button
                              type="button"
                              className="btn"
                              onClick={() => startAssignRoles(user)}
                            >
                              Assign Roles
                            </button>
                          </PermissionGate>
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
