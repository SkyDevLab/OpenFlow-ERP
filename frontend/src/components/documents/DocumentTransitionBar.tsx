export interface DocumentTransitionAction {
  label: string;
  onClick: () => void;
  variant?: 'primary' | 'default';
  disabled?: boolean;
  confirmMessage?: string;
}

export interface DocumentTransitionBarProps {
  actions: DocumentTransitionAction[];
}

export function DocumentTransitionBar({ actions }: DocumentTransitionBarProps) {
  if (actions.length === 0) {
    return null;
  }

  const handleActionClick = (action: DocumentTransitionAction) => {
    if (action.confirmMessage && !window.confirm(action.confirmMessage)) {
      return;
    }
    action.onClick();
  };

  return (
    <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', alignItems: 'center' }}>
      {actions.map((action, index) => (
        <button
          key={`${action.label}-${index}`}
          type="button"
          className={action.variant === 'primary' ? 'btn btn-primary' : 'btn'}
          disabled={action.disabled}
          onClick={() => handleActionClick(action)}
        >
          {action.label}
        </button>
      ))}
    </div>
  );
}
