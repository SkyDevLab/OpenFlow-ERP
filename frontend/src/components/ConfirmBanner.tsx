import React from 'react';

export interface ConfirmBannerProps {
  title: string;
  message?: string;
  onDismiss?: () => void;
  children?: React.ReactNode;
}

export function ConfirmBanner({ title, message, onDismiss, children }: ConfirmBannerProps) {
  return (
    <div
      role="status"
      aria-live="polite"
      style={{
        background: 'var(--color-success-soft)',
        border: '1px solid #bbf7d0',
        color: 'var(--color-success)',
        borderRadius: 'var(--radius-sm)',
        padding: '12px 14px',
        display: 'flex',
        justifyContent: 'space-between',
        alignItems: 'flex-start',
        gap: 12
      }}
    >
      <div style={{ display: 'flex', flexDirection: 'column', gap: 4 }}>
        <div style={{ fontWeight: 600 }}>{title}</div>
        {message && <div>{message}</div>}
        {children && <div style={{ marginTop: 4 }}>{children}</div>}
      </div>
      {onDismiss && (
        <button
          type="button"
          className="btn"
          onClick={onDismiss}
          aria-label="Dismiss notification"
          style={{ padding: '4px 10px', fontSize: 12, flexShrink: 0 }}
        >
          Dismiss
        </button>
      )}
    </div>
  );
}
