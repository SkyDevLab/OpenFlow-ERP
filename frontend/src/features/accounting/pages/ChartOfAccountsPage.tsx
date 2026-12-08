import React, { useMemo, useState } from 'react';
import {
  AccountDto,
  AccountTreeNodeDto,
  AccountType,
  ControlAccountType
} from '../../../api/accountingApi';
import { PermissionGate } from '../../../auth/PermissionGate';
import { usePermission } from '../../../auth/usePermission';
import { EmptyState } from '../../../components/EmptyState';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import { collectDescendantIds, filterAccountTree, flattenAccountTree, flattenAll } from '../accountTree';
import {
  useAccountTreeQuery,
  useCreateAccountMutation,
  useToggleAccountStatusMutation,
  useUpdateAccountMutation
} from '../hooks/useAccounting';
import { cellStyle, getErrorMessage, inputStyle, labelStyle } from '../ui';

type ActiveFilter = 'all' | 'active' | 'inactive';

const ACCOUNT_TYPES: AccountType[] = ['Asset', 'Liability', 'Equity', 'Revenue', 'Expense'];
const CONTROL_TYPES: ControlAccountType[] = ['AccountsReceivable', 'AccountsPayable', 'Inventory', 'Other'];

const TYPE_COLORS: Record<AccountType, { bg: string; fg: string }> = {
  Asset: { bg: 'var(--color-primary-soft)', fg: 'var(--color-primary)' },
  Liability: { bg: 'var(--color-warning-soft)', fg: 'var(--color-warning)' },
  Equity: { bg: 'var(--color-surface-muted)', fg: 'var(--color-text)' },
  Revenue: { bg: 'var(--color-success-soft)', fg: 'var(--color-success)' },
  Expense: { bg: 'var(--color-danger-soft)', fg: 'var(--color-danger)' }
};

interface FormState {
  editingId: string | null;
  code: string;
  name: string;
  description: string;
  type: AccountType;
  parentAccountId: string;
  isControlAccount: boolean;
  controlAccountType: ControlAccountType;
}

const emptyForm: FormState = {
  editingId: null,
  code: '',
  name: '',
  description: '',
  type: 'Asset',
  parentAccountId: '',
  isControlAccount: false,
  controlAccountType: 'Other'
};

function formFromAccount(account: AccountDto): FormState {
  return {
    editingId: account.id,
    code: account.code,
    name: account.name,
    description: account.description ?? '',
    type: account.type,
    parentAccountId: account.parentAccountId ?? '',
    isControlAccount: account.isControlAccount,
    controlAccountType: account.controlAccountType ?? 'Other'
  };
}

export function ChartOfAccountsPage() {
  const { hasPermission } = usePermission();
  const canManage = hasPermission('accounting.accounts.manage');

  const [search, setSearch] = useState('');
  const [typeFilter, setTypeFilter] = useState<AccountType | ''>('');
  const [activeFilter, setActiveFilter] = useState<ActiveFilter>('all');
  const [collapsed, setCollapsed] = useState<Set<string>>(new Set());
  const [form, setForm] = useState<FormState | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  const treeQuery = useAccountTreeQuery();
  const createMutation = useCreateAccountMutation();
  const updateMutation = useUpdateAccountMutation();
  const toggleMutation = useToggleAccountStatusMutation();

  const allNodes = useMemo(() => flattenAll(treeQuery.data ?? []), [treeQuery.data]);
  const isFiltering = search.trim() !== '' || typeFilter !== '' || activeFilter !== 'all';

  const rows = useMemo(() => {
    const filtered = filterAccountTree(
      treeQuery.data ?? [],
      (n) =>
        (typeFilter === '' || n.type === typeFilter) &&
        (activeFilter === 'all' || n.isActive === (activeFilter === 'active')),
      search
    );
    // While filtering, show every match with its ancestors expanded.
    return flattenAccountTree(filtered, isFiltering ? new Set() : collapsed);
  }, [treeQuery.data, typeFilter, activeFilter, search, collapsed, isFiltering]);

  const parentOptions = useMemo(() => {
    const editing = form?.editingId ? allNodes.find((n) => n.id === form.editingId) : undefined;
    const excluded: Set<string> = editing ? collectDescendantIds(editing) : new Set<string>();
    return allNodes.filter((n) => !excluded.has(n.id));
  }, [allNodes, form?.editingId]);

  const toggleCollapsed = (id: string) => {
    setCollapsed((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  };

  const setAllCollapsed = (collapse: boolean) => {
    setCollapsed(collapse ? new Set(allNodes.filter((n) => n.children.length > 0).map((n) => n.id)) : new Set());
  };

  const openCreate = (parent?: AccountTreeNodeDto) => {
    setFormError(null);
    setForm({
      ...emptyForm,
      parentAccountId: parent?.id ?? '',
      type: parent?.type ?? 'Asset'
    });
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!form) return;
    setFormError(null);

    const code = form.code.trim();
    const name = form.name.trim();
    if (!form.editingId && !code) {
      setFormError('Account code is required.');
      return;
    }
    if (!name) {
      setFormError('Account name is required.');
      return;
    }

    const shared = {
      name,
      description: form.description.trim() || null,
      parentAccountId: form.parentAccountId || null,
      isControlAccount: form.isControlAccount,
      controlAccountType: form.isControlAccount ? form.controlAccountType : null
    };

    try {
      if (form.editingId) {
        await updateMutation.mutateAsync({ id: form.editingId, req: shared });
      } else {
        await createMutation.mutateAsync({ ...shared, code, type: form.type });
      }
      setForm(null);
    } catch (err) {
      setFormError(getErrorMessage(err));
    }
  };

  const handleToggle = async (account: AccountDto) => {
    setActionError(null);
    try {
      await toggleMutation.mutateAsync({ id: account.id, activate: !account.isActive });
    } catch (err) {
      setActionError(getErrorMessage(err));
    }
  };

  const isSaving = createMutation.isPending || updateMutation.isPending;

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <PageHeader
        title="Chart of Accounts"
        subtitle="Maintain the hierarchical ledger accounts used by journal entries."
        actions={
          <PermissionGate permission="accounting.accounts.manage">
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => (form ? setForm(null) : openCreate())}
            >
              {form ? 'Close Form' : '+ New Account'}
            </button>
          </PermissionGate>
        }
      />

      {form && canManage && (
        <form className="card" onSubmit={handleSubmit} style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
          <div style={{ fontWeight: 600, fontSize: 16 }}>
            {form.editingId ? `Edit Account ${form.code}` : 'Create Account'}
          </div>
          {formError && <div className="alert-error">{formError}</div>}

          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', gap: 12 }}>
            <div>
              <label style={labelStyle} htmlFor="acct-code">Code *</label>
              <input
                id="acct-code"
                style={inputStyle}
                value={form.code}
                disabled={form.editingId !== null}
                onChange={(e) => setForm({ ...form, code: e.target.value })}
                placeholder="1000"
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="acct-name">Name *</label>
              <input
                id="acct-name"
                style={inputStyle}
                value={form.name}
                onChange={(e) => setForm({ ...form, name: e.target.value })}
                placeholder="Cash and Bank"
              />
            </div>
            <div>
              <label style={labelStyle} htmlFor="acct-type">Type *</label>
              <select
                id="acct-type"
                style={inputStyle}
                value={form.type}
                disabled={form.editingId !== null}
                onChange={(e) => setForm({ ...form, type: e.target.value as AccountType })}
              >
                {ACCOUNT_TYPES.map((t) => (
                  <option key={t} value={t}>{t}</option>
                ))}
              </select>
            </div>
            <div>
              <label style={labelStyle} htmlFor="acct-parent">Parent Account</label>
              <select
                id="acct-parent"
                style={inputStyle}
                value={form.parentAccountId}
                onChange={(e) => {
                  const parent = allNodes.find((n) => n.id === e.target.value);
                  setForm({
                    ...form,
                    parentAccountId: e.target.value,
                    type: parent && !form.editingId ? parent.type : form.type
                  });
                }}
              >
                <option value="">None (top level)</option>
                {parentOptions.map((n) => (
                  <option key={n.id} value={n.id}>
                    {n.code} — {n.name}
                  </option>
                ))}
              </select>
            </div>
            <div style={{ gridColumn: '1 / -1' }}>
              <label style={labelStyle} htmlFor="acct-desc">Description</label>
              <input
                id="acct-desc"
                style={inputStyle}
                value={form.description}
                onChange={(e) => setForm({ ...form, description: e.target.value })}
              />
            </div>
            <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
              <input
                id="acct-control"
                type="checkbox"
                checked={form.isControlAccount}
                onChange={(e) => setForm({ ...form, isControlAccount: e.target.checked })}
              />
              <label htmlFor="acct-control" style={{ fontSize: 13 }}>Control account</label>
            </div>
            {form.isControlAccount && (
              <div>
                <label style={labelStyle} htmlFor="acct-control-type">Control Type</label>
                <select
                  id="acct-control-type"
                  style={inputStyle}
                  value={form.controlAccountType}
                  onChange={(e) =>
                    setForm({ ...form, controlAccountType: e.target.value as ControlAccountType })
                  }
                >
                  {CONTROL_TYPES.map((t) => (
                    <option key={t} value={t}>{t.replace(/([a-z])([A-Z])/g, '$1 $2')}</option>
                  ))}
                </select>
              </div>
            )}
          </div>

          <div style={{ display: 'flex', gap: 8 }}>
            <button type="submit" className="btn btn-primary" disabled={isSaving}>
              {isSaving ? 'Saving...' : form.editingId ? 'Save Changes' : 'Create Account'}
            </button>
            <button type="button" className="btn" onClick={() => setForm(null)}>
              Cancel
            </button>
          </div>
        </form>
      )}

      {actionError && <div className="alert-error">{actionError}</div>}

      <div className="card" style={{ display: 'flex', gap: 12, flexWrap: 'wrap', alignItems: 'center' }}>
        <input
          type="search"
          aria-label="Search accounts"
          placeholder="Search by code or name..."
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          style={{ ...inputStyle, maxWidth: 300 }}
        />
        <select
          aria-label="Filter by type"
          value={typeFilter}
          onChange={(e) => setTypeFilter(e.target.value as AccountType | '')}
          style={{ ...inputStyle, maxWidth: 180 }}
        >
          <option value="">All types</option>
          {ACCOUNT_TYPES.map((t) => (
            <option key={t} value={t}>{t}</option>
          ))}
        </select>
        <div style={{ display: 'flex', gap: 6 }}>
          {(['all', 'active', 'inactive'] as ActiveFilter[]).map((f) => (
            <button
              key={f}
              type="button"
              className={activeFilter === f ? 'btn btn-primary' : 'btn'}
              onClick={() => setActiveFilter(f)}
            >
              {f.charAt(0).toUpperCase() + f.slice(1)}
            </button>
          ))}
        </div>
        <div style={{ display: 'flex', gap: 6, marginLeft: 'auto' }}>
          <button type="button" className="btn" onClick={() => setAllCollapsed(false)}>Expand all</button>
          <button type="button" className="btn" onClick={() => setAllCollapsed(true)}>Collapse all</button>
        </div>
      </div>

      {treeQuery.isLoading ? (
        <LoadingState label="Loading chart of accounts..." />
      ) : treeQuery.isError ? (
        <ErrorState message={getErrorMessage(treeQuery.error)} onRetry={() => treeQuery.refetch()} />
      ) : rows.length === 0 ? (
        <EmptyState
          title="No accounts found"
          description={isFiltering ? 'No accounts match the current filters.' : 'Create an account to start building your chart of accounts.'}
        />
      ) : (
        <div className="card" style={{ padding: 0, overflowX: 'auto' }}>
          <table style={{ width: '100%', borderCollapse: 'collapse' }}>
            <thead>
              <tr style={{ borderBottom: '1px solid var(--color-border)', textAlign: 'left' }}>
                <th style={cellStyle}>Account</th>
                <th style={cellStyle}>Type</th>
                <th style={cellStyle}>Normal Balance</th>
                <th style={cellStyle}>Flags</th>
                {canManage && <th style={{ ...cellStyle, textAlign: 'right' }}>Actions</th>}
              </tr>
            </thead>
            <tbody>
              {rows.map(({ node, depth }) => {
                const color = TYPE_COLORS[node.type];
                const hasChildren = node.children.length > 0;
                const isCollapsed = collapsed.has(node.id);
                return (
                  <tr
                    key={node.id}
                    style={{
                      borderBottom: '1px solid var(--color-border)',
                      opacity: node.isActive ? 1 : 0.6
                    }}
                  >
                    <td style={cellStyle}>
                      <div style={{ display: 'flex', alignItems: 'center', gap: 6, paddingLeft: depth * 22 }}>
                        {hasChildren && !isFiltering ? (
                          <button
                            type="button"
                            className="btn"
                            aria-label={`${isCollapsed ? 'Expand' : 'Collapse'} ${node.code}`}
                            aria-expanded={!isCollapsed}
                            onClick={() => toggleCollapsed(node.id)}
                            style={{ padding: '0 6px', minWidth: 24 }}
                          >
                            {isCollapsed ? '▸' : '▾'}
                          </button>
                        ) : (
                          <span style={{ display: 'inline-block', width: 24 }} />
                        )}
                        <span style={{ fontFamily: 'var(--font-mono)', fontWeight: 600 }}>{node.code}</span>
                        <span style={{ fontWeight: node.hasChildren ? 600 : 400 }}>{node.name}</span>
                      </div>
                    </td>
                    <td style={cellStyle}>
                      <span className="badge" style={{ background: color.bg, color: color.fg }}>
                        {node.type}
                      </span>
                    </td>
                    <td style={cellStyle}>{node.normalBalance}</td>
                    <td style={cellStyle}>
                      <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
                        {!node.isActive && <span className="badge">Inactive</span>}
                        {node.isControlAccount && (
                          <span className="badge">
                            Control{node.controlAccountType ? `: ${node.controlAccountType.replace(/([a-z])([A-Z])/g, '$1 $2')}` : ''}
                          </span>
                        )}
                        {!node.isPostable && <span className="badge">Header</span>}
                      </div>
                    </td>
                    {canManage && (
                      <td style={{ ...cellStyle, textAlign: 'right' }}>
                        <div style={{ display: 'inline-flex', gap: 6 }}>
                          <button type="button" className="btn" onClick={() => openCreate(node)}>
                            + Child
                          </button>
                          <button
                            type="button"
                            className="btn"
                            onClick={() => {
                              setFormError(null);
                              setForm(formFromAccount(node));
                            }}
                          >
                            Edit
                          </button>
                          <button
                            type="button"
                            className="btn"
                            disabled={toggleMutation.isPending}
                            onClick={() => handleToggle(node)}
                          >
                            {node.isActive ? 'Deactivate' : 'Activate'}
                          </button>
                        </div>
                      </td>
                    )}
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}
