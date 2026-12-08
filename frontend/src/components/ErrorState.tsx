export interface ErrorStateProps {
  title?: string;
  message: string;
  onRetry?: () => void;
}

export function ErrorState({ title = 'Unable to load data', message, onRetry }: ErrorStateProps) {
  return (
    <div className="alert-error" role="alert">
      <div style={{ fontWeight: 600, marginBottom: 4 }}>{title}</div>
      <div>{message}</div>
      {onRetry && (
        <button type="button" className="btn" style={{ marginTop: 10 }} onClick={onRetry}>
          Retry
        </button>
      )}
    </div>
  );
}
