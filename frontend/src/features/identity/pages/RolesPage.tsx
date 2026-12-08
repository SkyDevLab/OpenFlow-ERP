import React, { useEffect, useMemo, useState } from 'react';
import { PermissionGate } from '../../../auth/PermissionGate';
import { usePermission } from '../../../auth/usePermission';
import { PermissionDto, RoleDto } from '../../../api/identityAdminTypes';
import { ConfirmBanner } from '../../../components/ConfirmBanner';
import { EmptyState } from '../../../components/EmptyState';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import {
  useAssignRolePermissionsMutation,
  useCreateRoleMutation,
  usePermissionsQuery,
  useRolesQuery,
  useUpdateRoleMutation
} from '../hooks/useIdentityAdmin';

function getErrorMessage(error: unknown): string {
  return error instanceof Error ? error.message : 'An unexpected error occurred.';
}

export function RolesPage() {
  const { hasPermission } = usePermission();
  const canManageRoles = hasPermission('identity.roles.manage');

  const rolesQuery = useRolesQuery();
  const permissionsQuery = usePermissionsQuery(false);

  const createRoleMutation = useCreateRoleMutation();
  const updateRoleMutation = useUpdateRoleMutation();
  const assignPermissionsMutation = useAssignRolePermissionsMutation();

  const [banner, setBanner] = useState<{ title: string; message?: string } | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  // Create / Edit role form state
  const [showRoleForm, setShowRoleForm] = useState(false);
  const [editingRole, setEditingRole] = useState<RoleDto | null>(null);
  const [roleName, setRoleName] = useState('');
  const [roleDescription, setRoleDescription] = useState('');

  // Permission matrix state
  const [selectedRoleId, setSelectedRoleId] = useState<string | null>(null);
  const [selectedPermissionCodes, setSelectedPermissionCodes] = useState<string[]>([]);

  const selectedRole = useMemo(
    () => (rolesQuery.data ?? []).find((role) => role.id === selectedRoleId) ?? null,
    [rolesQuery.data, selectedRoleId]
  );

  useEffect(() => {
    if (!selectedRole) {
      return;
    }
    setSelectedPermissionCodes(selectedRole.permissions);
  }, [selectedRole]);

  const groupedPermissions = useMemo(() => {
    const groups = new Map<string, PermissionDto[]>();
    for (const permission of permissionsQuery.data ?? []) {
      const existing = groups.get(permission.moduleName) ?? [];
      existing.push(permission);
      groups.set(permission.moduleName, existing);
    }

    return Array.from(groups.entries())
      .sort(([a], [b]) => a.localeCompare(b))
      .map(([moduleName, permissions]) => ({
        moduleName,
        permissions: [...permissions].sort((a, b) => a.code.localeCompare(b.code))
      }));
  }, [permissionsQuery.data]);

  const openCreateForm = () => {
    setActionError(null);
    setEditingRole(null);
    setRoleName('');
    setRoleDescription('');
    setShowRoleForm(true);
  };

  const openEditForm = (role: RoleDto) => {
    setActionError(null);
    setEditingRole(role);
    setRoleName(role.name);
    setRoleDescription(role.description ?? '');
    setShowRoleForm(true);
  };

  const closeRoleForm = () => {
    setShowRoleForm(false);
    setEditingRole(null);
    setRoleName('');
    setRoleDescription('');
  };

  const handleRoleSubmit = async (event: React.FormEvent) => {
    event.preventDefault();
    setActionError(null);
    setBanner(null);

    const normalizedDescription = roleDescription.trim() || null;

    try {
      if (editingRole) {
        const updated = await updateRoleMutation.mutateAsync({
          id: editingRole.id,
          request: {
            name: roleName.trim(),
            description: normalizedDescription
          }
        });
        setBanner({
          title: 'Role updated',
          message: `Role "${updated.name}" has been updated.`
        });
      } else {
        const created = await createRoleMutation.mutateAsync({
          name: roleName.trim(),
          description: normalizedDescription
        });
        setBanner({
          title: 'Role created',
          message: `Role "${created.name}" has been created.`
        });
      }
      closeRoleForm();
    } catch (error) {
      setActionError(getErrorMessage(error));
    }
  };

  const togglePermission = (code: string) => {
    setSelectedPermissionCodes((prev) =>
      prev.includes(code) ? prev.filter((item) => item !== code) : [...prev, code]
    );
  };

  const toggleModulePermissions = (modulePermissions: PermissionDto[]) => {
    const codes = modulePermissions.map((permission) => permission.code);
    const allSelected = codes.every((code) => selectedPermissionCodes.includes(code));

    setSelectedPermissionCodes((prev) => {
      if (allSelected) {
        const codeSet = new Set(codes);
        return prev.filter((code) => !codeSet.has(code));
      }
      const next = new Set(prev);
      for (const code of codes) {
        next.add(code);
      }
      return Array.from(next);
    });
  };

  const handleSavePermissions = async (event: React.FormEvent) => {
    event.preventDefault();
    if (!selectedRole) {
      return;
    }
    setActionError(null);
    setBanner(null);

    try {
      await assignPermissionsMutation.mutateAsync({
        id: selectedRole.id,
        request: { permissionCodes: selectedPermissionCodes }
      });
      setBanner({
        title: 'Permissions updated',
        message: `Updated ${selectedPermissionCodes.length} permissions for "${selectedRole.name}".`
      });
    } catch (error) {
      setActionError(getErrorMessage(error));
    }
  };

  const isRoleMutating = createRoleMutation.isPending || updateRoleMutation.isPending;

  return (
    <div>
      <PageHeader
        title="Roles & Permissions"
        subtitle="Manage security roles and module permission assignments."
        actions={
          <PermissionGate permission="identity.roles.manage">
            <button
              type="button"
              className="btn btn-primary"
              onClick={showRoleForm && !editingRole ? closeRoleForm : openCreateForm}
            >
              {showRoleForm && !editingRole ? 'Close Create Form' : 'Create Role'}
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

        <PermissionGate permission="identity.roles.manage">
          {showRoleForm && (
            <div className="card">
              <h2 style={{ margin: '0 0 12px', fontSize: 16, fontWeight: 600 }}>
                {editingRole ? `Edit Role · ${editingRole.name}` : 'Create Role'}
              </h2>
              <form
                onSubmit={handleRoleSubmit}
                style={{ display: 'flex', flexDirection: 'column', gap: 12 }}
              >
                <div
                  style={{
                    display: 'grid',
                    gridTemplateColumns: 'repeat(auto-fit, minmax(240px, 1fr))',
                    gap: 12
                  }}
                >
                  <label style={{ display: 'flex', flexDirection: 'column', gap: 4 }}>
                    <span style={{ fontWeight: 500 }}>Role Name</span>
                    <input
                      type="text"
                      required
                      value={roleName}
                      onChange={(e) => setRoleName(e.target.value)}
                      placeholder="e.g. Warehouse Manager"
                      style={{
                        padding: '8px 10px',
                        borderRadius: 'var(--radius-sm)',
                        border: '1px solid var(--color-border)'
                      }}
                    />
                  </label>

                  <label style={{ display: 'flex', flexDirection: 'column', gap: 4 }}>
                    <span style={{ fontWeight: 500 }}>Description</span>
                    <input
                      type="text"
                      value={roleDescription}
                      onChange={(e) => setRoleDescription(e.target.value)}
                      placeholder="Optional description"
                      style={{
                        padding: '8px 10px',
                        borderRadius: 'var(--radius-sm)',
                        border: '1px solid var(--color-border)'
                      }}
                    />
                  </label>
                </div>

                <div style={{ display: 'flex', gap: 8 }}>
                  <button
                    type="submit"
                    className="btn btn-primary"
                    disabled={isRoleMutating}
                  >
                    {isRoleMutating
                      ? 'Saving...'
                      : editingRole
                        ? 'Save Role'
                        : 'Create Role'}
                  </button>
                  <button type="button" className="btn" onClick={closeRoleForm}>
                    Cancel
                  </button>
                </div>
              </form>
            </div>
          )}
        </PermissionGate>

        <div className="card">
          {rolesQuery.isLoading ? (
            <LoadingState label="Loading roles..." />
          ) : rolesQuery.isError ? (
            <ErrorState
              message={getErrorMessage(rolesQuery.error)}
              onRetry={() => void rolesQuery.refetch()}
            />
          ) : (rolesQuery.data ?? []).length === 0 ? (
            <EmptyState
              title="No roles defined"
              description="Create a role to start assigning permissions."
            />
          ) : (
            <div style={{ overflowX: 'auto' }}>
              <table style={{ width: '100%', borderCollapse: 'collapse', textAlign: 'left' }}>
                <thead>
                  <tr style={{ borderBottom: '1px solid var(--color-border)' }}>
                    <th style={{ padding: '10px 8px' }}>Role</th>
                    <th style={{ padding: '10px 8px' }}>Description</th>
                    <th style={{ padding: '10px 8px' }}>Type</th>
                    <th style={{ padding: '10px 8px' }}>Status</th>
                    <th style={{ padding: '10px 8px' }}>Permissions</th>
                    <th style={{ padding: '10px 8px' }}>Actions</th>
                  </tr>
                </thead>
                <tbody>
                  {(rolesQuery.data ?? []).map((role) => (
                    <tr
                      key={role.id}
                      style={{
                        borderBottom: '1px solid var(--color-border)',
                        background:
                          selectedRoleId === role.id ? 'var(--color-primary-soft)' : undefined
                      }}
                    >
                      <td style={{ padding: '10px 8px', fontWeight: 600 }}>{role.name}</td>
                      <td style={{ padding: '10px 8px', color: 'var(--color-text-muted)' }}>
                        {role.description || '—'}
                      </td>
                      <td style={{ padding: '10px 8px' }}>
                        <span className="badge">
                          {role.isSystemRole ? 'System' : 'Custom'}
                        </span>
                      </td>
                      <td style={{ padding: '10px 8px' }}>
                        <span
                          className="badge"
                          style={{
                            background: role.isActive
                              ? 'var(--color-success-soft)'
                              : 'var(--color-surface-muted)',
                            color: role.isActive
                              ? 'var(--color-success)'
                              : 'var(--color-text-muted)'
                          }}
                        >
                          {role.isActive ? 'Active' : 'Inactive'}
                        </span>
                      </td>
                      <td style={{ padding: '10px 8px' }}>{role.permissions.length}</td>
                      <td style={{ padding: '10px 8px' }}>
                        <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
                          <button
                            type="button"
                            className={`btn${selectedRoleId === role.id ? ' btn-primary' : ''}`}
                            onClick={() => {
                              setActionError(null);
                              setSelectedRoleId(role.id);
                            }}
                          >
                            Permissions
                          </button>
                          <PermissionGate permission="identity.roles.manage">
                            <button
                              type="button"
                              className="btn"
                              onClick={() => openEditForm(role)}
                            >
                              Edit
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

        {selectedRole && (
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
              <div>
                <h2 style={{ margin: 0, fontSize: 16, fontWeight: 600 }}>
                  Permission Matrix · {selectedRole.name}
                </h2>
                <p style={{ margin: '4px 0 0', color: 'var(--color-text-muted)' }}>
                  {selectedPermissionCodes.length} permission(s) selected
                </p>
              </div>
              <button
                type="button"
                className="btn"
                onClick={() => setSelectedRoleId(null)}
              >
                Close Matrix
              </button>
            </div>

            {permissionsQuery.isLoading ? (
              <LoadingState label="Loading permissions..." />
            ) : permissionsQuery.isError ? (
              <ErrorState
                message={getErrorMessage(permissionsQuery.error)}
                onRetry={() => void permissionsQuery.refetch()}
              />
            ) : groupedPermissions.length === 0 ? (
              <EmptyState title="No permissions available" />
            ) : (
              <form
                onSubmit={handleSavePermissions}
                style={{ display: 'flex', flexDirection: 'column', gap: 16 }}
              >
                {groupedPermissions.map((group) => {
                  const allChecked = group.permissions.every((permission) =>
                    selectedPermissionCodes.includes(permission.code)
                  );
                  return (
                    <div
                      key={group.moduleName}
                      style={{
                        border: '1px solid var(--color-border)',
                        borderRadius: 'var(--radius-sm)',
                        padding: 12
                      }}
                    >
                      <div
                        style={{
                          display: 'flex',
                          justifyContent: 'space-between',
                          alignItems: 'center',
                          marginBottom: 10,
                          paddingBottom: 8,
                          borderBottom: '1px solid var(--color-border)'
                        }}
                      >
                        <strong style={{ fontSize: 14 }}>{group.moduleName}</strong>
                        <PermissionGate permission="identity.roles.manage">
                          <button
                            type="button"
                            className="btn"
                            style={{ padding: '4px 10px', fontSize: 12 }}
                            onClick={() => toggleModulePermissions(group.permissions)}
                          >
                            {allChecked ? 'Clear Module' : 'Select All'}
                          </button>
                        </PermissionGate>
                      </div>

                      <div
                        style={{
                          display: 'grid',
                          gridTemplateColumns: 'repeat(auto-fill, minmax(260px, 1fr))',
                          gap: 10
                        }}
                      >
                        {group.permissions.map((permission) => (
                          <label
                            key={permission.id}
                            style={{
                              display: 'flex',
                              alignItems: 'flex-start',
                              gap: 8,
                              padding: 8,
                              borderRadius: 'var(--radius-sm)',
                              background: 'var(--color-bg)',
                              cursor: canManageRoles ? 'pointer' : 'default'
                            }}
                          >
                            <input
                              type="checkbox"
                              disabled={!canManageRoles}
                              checked={selectedPermissionCodes.includes(permission.code)}
                              onChange={() => togglePermission(permission.code)}
                              style={{ marginTop: 3 }}
                            />
                            <div>
                              <div style={{ fontWeight: 500 }}>{permission.displayName}</div>
                              <div
                                style={{
                                  fontFamily: 'var(--font-mono)',
                                  fontSize: 12,
                                  color: 'var(--color-text-muted)'
                                }}
                              >
                                {permission.code}
                              </div>
                              {permission.description && (
                                <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                                  {permission.description}
                                </div>
                              )}
                            </div>
                          </label>
                        ))}
                      </div>
                    </div>
                  );
                })}

                <PermissionGate permission="identity.roles.manage">
                  <div style={{ display: 'flex', gap: 8 }}>
                    <button
                      type="submit"
                      className="btn btn-primary"
                      disabled={assignPermissionsMutation.isPending}
                    >
                      {assignPermissionsMutation.isPending
                        ? 'Saving Permissions...'
                        : 'Save Permissions'}
                    </button>
                  </div>
                </PermissionGate>
              </form>
            )}
          </div>
        )}
      </div>
    </div>
  );
}
