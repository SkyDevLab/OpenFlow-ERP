import React, { useMemo, useState } from 'react';
import {
  AllocatedDocumentNumber,
  NumberSequenceDto,
  SequenceResetPolicy,
  SequenceResetPolicyValue
} from '../../../api/organizationSequencesApi';
import { ApiError } from '../../../api/types';
import { PermissionGate } from '../../../auth/PermissionGate';
import { usePermission } from '../../../auth/usePermission';
import { ErrorState } from '../../../components/ErrorState';
import { LoadingState } from '../../../components/LoadingState';
import { PageHeader } from '../../../components/PageHeader';
import {
  useAllocateNextNumberMutation,
  useCreateNumberSequenceMutation,
  useNumberSequencesQuery,
  useUpdateNumberSequenceMutation
} from '../hooks/useNumberSequences';

const inputStyle: React.CSSProperties = {
  width: '100%',
  padding: '8px 10px',
  borderRadius: 'var(--radius-sm)',
  border: '1px solid var(--color-border)',
  background: 'var(--color-surface)',
  color: 'var(--color-text)'
};

const labelStyle: React.CSSProperties = {
  display: 'block',
  fontWeight: 500,
  marginBottom: 4,
  fontSize: 13
};

const tableStyle: React.CSSProperties = {
  width: '100%',
  borderCollapse: 'collapse'
};

const thStyle: React.CSSProperties = {
  textAlign: 'left',
  padding: '10px 12px',
  borderBottom: '1px solid var(--color-border)',
  fontSize: 12,
  fontWeight: 600,
  textTransform: 'uppercase',
  letterSpacing: '0.03em',
  color: 'var(--color-text-muted)'
};

const tdStyle: React.CSSProperties = {
  padding: '10px 12px',
  borderBottom: '1px solid var(--color-border)',
  verticalAlign: 'middle'
};

const successBannerStyle: React.CSSProperties = {
  background: 'var(--color-success-soft)',
  border: '1px solid #bbf7d0',
  color: 'var(--color-success)',
  borderRadius: 'var(--radius-sm)',
  padding: '10px 12px',
  marginBottom: 14
};

const infoBannerStyle: React.CSSProperties = {
  background: 'var(--color-primary-soft)',
  border: '1px solid #bfdbfe',
  color: 'var(--color-primary)',
  borderRadius: 'var(--radius-sm)',
  padding: '10px 12px',
  marginBottom: 14,
  fontSize: 13
};

const previewBoxStyle: React.CSSProperties = {
  display: 'inline-flex',
  alignItems: 'center',
  gap: 8,
  padding: '6px 10px',
  borderRadius: 'var(--radius-sm)',
  background: 'var(--color-surface-muted)',
  border: '1px solid var(--color-border)',
  fontFamily: 'monospace',
  fontWeight: 600,
  fontSize: 13
};

function getErrorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    return error.detail || error.title || error.message;
  }
  if (error instanceof Error) {
    return error.message;
  }
  return 'An unexpected error occurred.';
}

function toPolicyValue(policy: SequenceResetPolicy | string): SequenceResetPolicyValue {
  return policy === 'None' ? 0 : 1;
}

export function formatNumberSequencePreview(
  prefix: string,
  nextNumber: number,
  paddingLength: number,
  resetPolicy: SequenceResetPolicy | SequenceResetPolicyValue | string,
  year: number = new Date().getFullYear()
): string {
  const safePadding = Math.max(1, Math.min(12, Math.floor(Number(paddingLength)) || 5));
  const safeNext = Math.max(1, Math.floor(Number(nextNumber)) || 1);
  const padded = String(safeNext).padStart(safePadding, '0');
  const isYearly = resetPolicy === 'Yearly' || resetPolicy === 1;
  return isYearly ? `${prefix}${year}-${padded}` : `${prefix}${padded}`;
}

export function NumberSequencesPage() {
  const { hasPermission } = usePermission();
  const canRead = hasPermission('organization.sequences.read');
  const canManage = hasPermission('organization.sequences.manage');
  const canAllocate = hasPermission('organization.sequences.allocate');

  const sequencesQuery = useNumberSequencesQuery(canRead);
  const createMutation = useCreateNumberSequenceMutation();
  const updateMutation = useUpdateNumberSequenceMutation();
  const allocateMutation = useAllocateNextNumberMutation();

  // Create form state
  const [showCreateForm, setShowCreateForm] = useState(false);
  const [createDocType, setCreateDocType] = useState('');
  const [createPrefix, setCreatePrefix] = useState('');
  const [createStartingNumber, setCreateStartingNumber] = useState<number>(1);
  const [createPaddingLength, setCreatePaddingLength] = useState<number>(5);
  const [createResetPolicy, setCreateResetPolicy] = useState<SequenceResetPolicyValue>(1);
  const [createError, setCreateError] = useState<string | null>(null);

  // Edit form state
  const [editingSequence, setEditingSequence] = useState<NumberSequenceDto | null>(null);
  const [editPrefix, setEditPrefix] = useState('');
  const [editPaddingLength, setEditPaddingLength] = useState<number>(5);
  const [editResetPolicy, setEditResetPolicy] = useState<SequenceResetPolicyValue>(1);
  const [editError, setEditError] = useState<string | null>(null);

  // Action feedback state
  const [statusMessage, setStatusMessage] = useState<string | null>(null);
  const [allocatedResult, setAllocatedResult] = useState<AllocatedDocumentNumber | null>(null);
  const [allocateError, setAllocateError] = useState<string | null>(null);
  const [allocatingDocType, setAllocatingDocType] = useState<string | null>(null);

  const currentYear = useMemo(() => new Date().getFullYear(), []);

  const createPreview = useMemo(
    () =>
      formatNumberSequencePreview(
        createPrefix.trim() || 'DOC-',
        createStartingNumber,
        createPaddingLength,
        createResetPolicy,
        currentYear
      ),
    [createPrefix, createStartingNumber, createPaddingLength, createResetPolicy, currentYear]
  );

  const editPreview = useMemo(() => {
    if (!editingSequence) {
      return '';
    }
    return formatNumberSequencePreview(
      editPrefix.trim() || editingSequence.prefix,
      editingSequence.nextNumber,
      editPaddingLength,
      editResetPolicy,
      editingSequence.lastResetYear ?? currentYear
    );
  }, [editingSequence, editPrefix, editPaddingLength, editResetPolicy, currentYear]);

  const startEditing = (seq: NumberSequenceDto) => {
    setEditingSequence(seq);
    setEditPrefix(seq.prefix);
    setEditPaddingLength(seq.paddingLength);
    setEditResetPolicy(toPolicyValue(seq.resetPolicy));
    setEditError(null);
    setStatusMessage(null);
  };

  const handleCreateSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setCreateError(null);
    setStatusMessage(null);

    const normalizedType = createDocType.trim().toUpperCase();
    if (!/^[A-Z0-9_]{2,50}$/.test(normalizedType)) {
      setCreateError(
        'Document type must be 2–50 uppercase letters, digits, or underscores (e.g., PURCHASE_ORDER).'
      );
      return;
    }

    const trimmedPrefix = createPrefix.trim();
    if (!trimmedPrefix || trimmedPrefix.length > 20) {
      setCreateError('Prefix is required and must not exceed 20 characters.');
      return;
    }

    if (!Number.isInteger(createStartingNumber) || createStartingNumber < 1) {
      setCreateError('Starting number must be at least 1.');
      return;
    }

    if (!Number.isInteger(createPaddingLength) || createPaddingLength < 1 || createPaddingLength > 12) {
      setCreateError('Padding length must be between 1 and 12.');
      return;
    }

    try {
      const created = await createMutation.mutateAsync({
        documentType: normalizedType,
        prefix: trimmedPrefix,
        startingNumber: createStartingNumber,
        paddingLength: createPaddingLength,
        resetPolicy: createResetPolicy
      });
      setCreateDocType('');
      setCreatePrefix('');
      setCreateStartingNumber(1);
      setCreatePaddingLength(5);
      setCreateResetPolicy(1);
      setShowCreateForm(false);
      setStatusMessage(`Created number sequence for ${created.documentType}.`);
    } catch (err) {
      setCreateError(getErrorMessage(err));
    }
  };

  const handleEditSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!editingSequence) {
      return;
    }

    setEditError(null);
    setStatusMessage(null);

    const trimmedPrefix = editPrefix.trim();
    if (!trimmedPrefix || trimmedPrefix.length > 20) {
      setEditError('Prefix is required and must not exceed 20 characters.');
      return;
    }

    if (!Number.isInteger(editPaddingLength) || editPaddingLength < 1 || editPaddingLength > 12) {
      setEditError('Padding length must be between 1 and 12.');
      return;
    }

    try {
      const updated = await updateMutation.mutateAsync({
        documentType: editingSequence.documentType,
        request: {
          prefix: trimmedPrefix,
          paddingLength: editPaddingLength,
          resetPolicy: editResetPolicy
        }
      });
      setEditingSequence(null);
      setStatusMessage(`Updated number sequence for ${updated.documentType}.`);
    } catch (err) {
      setEditError(getErrorMessage(err));
    }
  };

  const handleTestAllocate = async (documentType: string) => {
    setAllocateError(null);
    setAllocatedResult(null);
    setAllocatingDocType(documentType);

    try {
      const result = await allocateMutation.mutateAsync({ documentType });
      setAllocatedResult(result);
    } catch (err) {
      setAllocateError(getErrorMessage(err));
    } finally {
      setAllocatingDocType(null);
    }
  };

  if (!canRead) {
    return (
      <div>
        <PageHeader
          title="Number Sequences"
          subtitle="Configure document numbering prefixes, zero-padding, and annual reset policies."
        />
        <ErrorState
          title="Access restricted"
          message="You do not have permission (organization.sequences.read) to view number sequences."
        />
      </div>
    );
  }

  return (
    <div>
      <PageHeader
        title="Number Sequences"
        subtitle="Configure document numbering prefixes, zero-padding, and annual reset policies."
        actions={
          <PermissionGate permission="organization.sequences.manage">
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => {
                setShowCreateForm((prev) => !prev);
                setCreateError(null);
                setStatusMessage(null);
              }}
            >
              {showCreateForm ? 'Close Create Form' : 'New Number Sequence'}
            </button>
          </PermissionGate>
        }
      />

      {!canManage && (
        <div style={infoBannerStyle} role="note">
          You have read-only access. Contact an administrator with{' '}
          <code>organization.sequences.manage</code> permission to create or edit number sequences.
        </div>
      )}

      {statusMessage && (
        <div style={successBannerStyle} role="status">
          {statusMessage}
        </div>
      )}

      {allocatedResult && (
        <div style={successBannerStyle} role="status">
          <strong>Allocated real sequence number:</strong>{' '}
          <code>{allocatedResult.formattedNumber}</code> for{' '}
          <strong>{allocatedResult.documentType}</strong> (sequence value:{' '}
          {allocatedResult.sequenceValue}). The next number in the database has been incremented.
        </div>
      )}

      {allocateError && (
        <div className="alert-error" role="alert" style={{ marginBottom: 14 }}>
          {allocateError}
        </div>
      )}

      {canManage && showCreateForm && (
        <section className="card" style={{ marginBottom: 20 }}>
          <h2 style={{ margin: '0 0 12px', fontSize: 17, fontWeight: 600 }}>
            Create Number Sequence
          </h2>

          {createError && (
            <div className="alert-error" role="alert" style={{ marginBottom: 14 }}>
              {createError}
            </div>
          )}

          <form onSubmit={(e) => void handleCreateSubmit(e)}>
            <div
              style={{
                display: 'grid',
                gridTemplateColumns: 'repeat(auto-fit, minmax(210px, 1fr))',
                gap: 14
              }}
            >
              <div>
                <label htmlFor="seq-create-doctype" style={labelStyle}>
                  Document Type *
                </label>
                <input
                  id="seq-create-doctype"
                  type="text"
                  value={createDocType}
                  onChange={(e) => setCreateDocType(e.target.value.toUpperCase())}
                  placeholder="PURCHASE_ORDER"
                  required
                  style={inputStyle}
                />
                <span style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                  2–50 uppercase letters, digits, or underscores.
                </span>
              </div>

              <div>
                <label htmlFor="seq-create-prefix" style={labelStyle}>
                  Prefix *
                </label>
                <input
                  id="seq-create-prefix"
                  type="text"
                  maxLength={20}
                  value={createPrefix}
                  onChange={(e) => setCreatePrefix(e.target.value)}
                  placeholder="PO-"
                  required
                  style={inputStyle}
                />
              </div>

              <div>
                <label htmlFor="seq-create-start" style={labelStyle}>
                  Starting Number *
                </label>
                <input
                  id="seq-create-start"
                  type="number"
                  min={1}
                  value={createStartingNumber}
                  onChange={(e) => setCreateStartingNumber(Number(e.target.value))}
                  required
                  style={inputStyle}
                />
              </div>

              <div>
                <label htmlFor="seq-create-padding" style={labelStyle}>
                  Padding Length (1–12) *
                </label>
                <input
                  id="seq-create-padding"
                  type="number"
                  min={1}
                  max={12}
                  value={createPaddingLength}
                  onChange={(e) => setCreatePaddingLength(Number(e.target.value))}
                  required
                  style={inputStyle}
                />
              </div>

              <div>
                <label htmlFor="seq-create-policy" style={labelStyle}>
                  Reset Policy *
                </label>
                <select
                  id="seq-create-policy"
                  value={createResetPolicy}
                  onChange={(e) => setCreateResetPolicy(Number(e.target.value) as SequenceResetPolicyValue)}
                  style={inputStyle}
                >
                  <option value={1}>Yearly (includes year, resets annually)</option>
                  <option value={0}>None (continuous sequence)</option>
                </select>
              </div>
            </div>

            <div
              style={{
                marginTop: 16,
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'space-between',
                flexWrap: 'wrap',
                gap: 12
              }}
            >
              <div style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
                <span style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>
                  Live Format Preview:
                </span>
                <span style={previewBoxStyle} data-testid="create-format-preview">
                  {createPreview}
                </span>
              </div>

              <div style={{ display: 'flex', gap: 8 }}>
                <button
                  type="button"
                  className="btn"
                  onClick={() => {
                    setShowCreateForm(false);
                    setCreateError(null);
                  }}
                >
                  Cancel
                </button>
                <button
                  type="submit"
                  className="btn btn-primary"
                  disabled={createMutation.isPending}
                >
                  {createMutation.isPending ? 'Creating...' : 'Create Sequence'}
                </button>
              </div>
            </div>
          </form>
        </section>
      )}

      {canManage && editingSequence && (
        <section className="card" style={{ marginBottom: 20 }}>
          <div
            style={{
              display: 'flex',
              justifyContent: 'space-between',
              alignItems: 'center',
              marginBottom: 12,
              flexWrap: 'wrap',
              gap: 8
            }}
          >
            <h2 style={{ margin: 0, fontSize: 17, fontWeight: 600 }}>
              Edit Configuration: <code>{editingSequence.documentType}</code>
            </h2>
            <span className="badge">Next Number: {editingSequence.nextNumber}</span>
          </div>

          {editError && (
            <div className="alert-error" role="alert" style={{ marginBottom: 14 }}>
              {editError}
            </div>
          )}

          <form onSubmit={(e) => void handleEditSubmit(e)}>
            <div
              style={{
                display: 'grid',
                gridTemplateColumns: 'repeat(auto-fit, minmax(210px, 1fr))',
                gap: 14
              }}
            >
              <div>
                <label htmlFor="seq-edit-prefix" style={labelStyle}>
                  Prefix *
                </label>
                <input
                  id="seq-edit-prefix"
                  type="text"
                  maxLength={20}
                  value={editPrefix}
                  onChange={(e) => setEditPrefix(e.target.value)}
                  required
                  style={inputStyle}
                />
              </div>

              <div>
                <label htmlFor="seq-edit-padding" style={labelStyle}>
                  Padding Length (1–12) *
                </label>
                <input
                  id="seq-edit-padding"
                  type="number"
                  min={1}
                  max={12}
                  value={editPaddingLength}
                  onChange={(e) => setEditPaddingLength(Number(e.target.value))}
                  required
                  style={inputStyle}
                />
              </div>

              <div>
                <label htmlFor="seq-edit-policy" style={labelStyle}>
                  Reset Policy *
                </label>
                <select
                  id="seq-edit-policy"
                  value={editResetPolicy}
                  onChange={(e) => setEditResetPolicy(Number(e.target.value) as SequenceResetPolicyValue)}
                  style={inputStyle}
                >
                  <option value={1}>Yearly</option>
                  <option value={0}>None</option>
                </select>
              </div>
            </div>

            <div
              style={{
                marginTop: 16,
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'space-between',
                flexWrap: 'wrap',
                gap: 12
              }}
            >
              <div style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
                <span style={{ fontSize: 13, color: 'var(--color-text-muted)' }}>
                  Live Format Preview:
                </span>
                <span style={previewBoxStyle} data-testid="edit-format-preview">
                  {editPreview}
                </span>
              </div>

              <div style={{ display: 'flex', gap: 8 }}>
                <button
                  type="button"
                  className="btn"
                  onClick={() => {
                    setEditingSequence(null);
                    setEditError(null);
                  }}
                >
                  Cancel
                </button>
                <button
                  type="submit"
                  className="btn btn-primary"
                  disabled={updateMutation.isPending}
                >
                  {updateMutation.isPending ? 'Saving...' : 'Save Changes'}
                </button>
              </div>
            </div>
          </form>
        </section>
      )}

      {sequencesQuery.isLoading && <LoadingState label="Loading number sequences..." />}

      {sequencesQuery.isError && (
        <ErrorState
          title="Unable to load number sequences"
          message={getErrorMessage(sequencesQuery.error)}
          onRetry={() => void sequencesQuery.refetch()}
        />
      )}

      {!sequencesQuery.isLoading && !sequencesQuery.isError && (
        <section className="card">
          <div
            style={{
              display: 'flex',
              justifyContent: 'space-between',
              alignItems: 'center',
              marginBottom: 12,
              flexWrap: 'wrap',
              gap: 8
            }}
          >
            <h2 style={{ margin: 0, fontSize: 17, fontWeight: 600 }}>Configured Sequences</h2>
            {canAllocate && (
              <span style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
                Note: &ldquo;Test Allocate Next&rdquo; consumes a real concurrency-safe sequence number
                from the backend.
              </span>
            )}
          </div>

          {(!sequencesQuery.data || sequencesQuery.data.length === 0) ? (
            <div style={{ padding: '20px 0', color: 'var(--color-text-muted)' }}>
              No number sequences have been configured yet.
            </div>
          ) : (
            <div style={{ overflowX: 'auto' }}>
              <table style={tableStyle}>
                <thead>
                  <tr>
                    <th style={thStyle}>Document Type</th>
                    <th style={thStyle}>Prefix</th>
                    <th style={thStyle}>Next Number</th>
                    <th style={thStyle}>Padding</th>
                    <th style={thStyle}>Reset Policy</th>
                    <th style={thStyle}>Last Reset Year</th>
                    <th style={thStyle}>Format Preview</th>
                    {(canManage || canAllocate) && <th style={thStyle}>Actions</th>}
                  </tr>
                </thead>
                <tbody>
                  {sequencesQuery.data.map((seq) => {
                    const preview = formatNumberSequencePreview(
                      seq.prefix,
                      seq.nextNumber,
                      seq.paddingLength,
                      seq.resetPolicy,
                      seq.lastResetYear ?? currentYear
                    );
                    const isAllocatingThis =
                      allocateMutation.isPending && allocatingDocType === seq.documentType;

                    return (
                      <tr key={seq.id}>
                        <td style={tdStyle}>
                          <code>{seq.documentType}</code>
                        </td>
                        <td style={tdStyle}>
                          <code>{seq.prefix}</code>
                        </td>
                        <td style={tdStyle}>{seq.nextNumber}</td>
                        <td style={tdStyle}>{seq.paddingLength}</td>
                        <td style={tdStyle}>
                          <span className="badge">{seq.resetPolicy}</span>
                        </td>
                        <td style={tdStyle}>{seq.lastResetYear ?? '—'}</td>
                        <td style={tdStyle}>
                          <span style={previewBoxStyle}>{preview}</span>
                        </td>
                        {(canManage || canAllocate) && (
                          <td style={tdStyle}>
                            <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                              <PermissionGate permission="organization.sequences.manage">
                                <button
                                  type="button"
                                  className="btn"
                                  style={{ padding: '4px 10px', fontSize: 12 }}
                                  onClick={() => startEditing(seq)}
                                >
                                  Edit
                                </button>
                              </PermissionGate>
                              <PermissionGate permission="organization.sequences.allocate">
                                <button
                                  type="button"
                                  className="btn"
                                  style={{ padding: '4px 10px', fontSize: 12 }}
                                  disabled={isAllocatingThis}
                                  title="Consumes a real concurrency-safe sequence number from the backend"
                                  onClick={() => void handleTestAllocate(seq.documentType)}
                                >
                                  {isAllocatingThis ? 'Allocating...' : 'Test Allocate Next'}
                                </button>
                              </PermissionGate>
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
        </section>
      )}
    </div>
  );
}
