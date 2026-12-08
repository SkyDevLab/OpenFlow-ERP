export function LoadingState({ label = 'Loading...' }: { label?: string }) {
  return (
    <div className="card" role="status" aria-live="polite">
      <span style={{ color: 'var(--color-text-muted)' }}>{label}</span>
    </div>
  );
}
