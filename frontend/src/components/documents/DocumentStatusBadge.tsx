export interface DocumentStatusBadgeProps {
  status: string;
}

interface StatusStyle {
  label: string;
  background: string;
  color: string;
  borderColor: string;
}

const STATUS_STYLES: Record<string, StatusStyle> = {
  draft: {
    label: 'Draft',
    background: 'var(--color-surface-muted)',
    color: 'var(--color-text-muted)',
    borderColor: 'var(--color-border)'
  },
  submitted: {
    label: 'Submitted',
    background: 'var(--color-primary-soft)',
    color: 'var(--color-primary)',
    borderColor: '#bfdbfe'
  },
  sent: {
    label: 'Sent',
    background: 'var(--color-primary-soft)',
    color: 'var(--color-primary)',
    borderColor: '#bfdbfe'
  },
  confirmed: {
    label: 'Confirmed',
    background: 'var(--color-primary-soft)',
    color: 'var(--color-primary)',
    borderColor: '#bfdbfe'
  },
  partiallyreceived: {
    label: 'Partially Received',
    background: 'var(--color-warning-soft)',
    color: 'var(--color-warning)',
    borderColor: '#fde68a'
  },
  partiallydelivered: {
    label: 'Partially Delivered',
    background: 'var(--color-warning-soft)',
    color: 'var(--color-warning)',
    borderColor: '#fde68a'
  },
  received: {
    label: 'Received',
    background: 'var(--color-success-soft)',
    color: 'var(--color-success)',
    borderColor: '#bbf7d0'
  },
  delivered: {
    label: 'Delivered',
    background: 'var(--color-success-soft)',
    color: 'var(--color-success)',
    borderColor: '#bbf7d0'
  },
  converted: {
    label: 'Converted',
    background: 'var(--color-success-soft)',
    color: 'var(--color-success)',
    borderColor: '#bbf7d0'
  },
  posted: {
    label: 'Posted',
    background: 'var(--color-success-soft)',
    color: 'var(--color-success)',
    borderColor: '#bbf7d0'
  },
  reversed: {
    label: 'Reversed',
    background: 'var(--color-warning-soft)',
    color: 'var(--color-warning)',
    borderColor: '#fde68a'
  },
  cancelled: {
    label: 'Cancelled',
    background: 'var(--color-danger-soft)',
    color: 'var(--color-danger)',
    borderColor: '#fecaca'
  }
};

export function DocumentStatusBadge({ status }: DocumentStatusBadgeProps) {
  const normalized = status.trim().toLowerCase();
  const style = STATUS_STYLES[normalized] ?? {
    label: status,
    background: 'var(--color-surface-muted)',
    color: 'var(--color-text-muted)',
    borderColor: 'var(--color-border)'
  };

  return (
    <span
      className="badge"
      style={{
        background: style.background,
        color: style.color,
        border: `1px solid ${style.borderColor}`
      }}
    >
      {style.label}
    </span>
  );
}
