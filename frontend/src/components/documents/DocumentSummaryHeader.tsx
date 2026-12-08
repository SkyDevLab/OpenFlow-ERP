import { Link } from 'react-router-dom';
import { DocumentStatusBadge } from './DocumentStatusBadge';

export interface DocumentSummaryHeaderProps {
  documentNumber: string;
  status: string;
  partyLabel: string;
  partyName: string;
  documentDate: string;
  expectedDateLabel?: string;
  expectedDate?: string | null;
  currencyCode?: string | null;
  referenceNumber?: string | null;
  backTo?: string;
  backLabel?: string;
}

function formatDocumentDate(value: string): string {
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? value : date.toLocaleDateString();
}

export function DocumentSummaryHeader({
  documentNumber,
  status,
  partyLabel,
  partyName,
  documentDate,
  expectedDateLabel = 'Expected Date',
  expectedDate,
  currencyCode,
  referenceNumber,
  backTo,
  backLabel = 'Back'
}: DocumentSummaryHeaderProps) {
  return (
    <div
      className="card"
      style={{
        display: 'flex',
        flexDirection: 'column',
        gap: 14
      }}
    >
      <div
        style={{
          display: 'flex',
          justifyContent: 'space-between',
          alignItems: 'center',
          gap: 12,
          flexWrap: 'wrap'
        }}
      >
        <div style={{ display: 'flex', alignItems: 'center', gap: 10, flexWrap: 'wrap' }}>
          <span style={{ fontSize: 18, fontWeight: 700, fontFamily: 'var(--font-mono)' }}>
            {documentNumber}
          </span>
          <DocumentStatusBadge status={status} />
        </div>
        {backTo && (
          <Link to={backTo} className="btn">
            ← {backLabel}
          </Link>
        )}
      </div>

      <div
        style={{
          display: 'grid',
          gridTemplateColumns: 'repeat(auto-fit, minmax(160px, 1fr))',
          gap: 12
        }}
      >
        <div>
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>{partyLabel}</div>
          <div style={{ fontWeight: 600 }}>{partyName}</div>
        </div>
        <div>
          <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Document Date</div>
          <div style={{ fontWeight: 500 }}>{formatDocumentDate(documentDate)}</div>
        </div>
        {expectedDate && (
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>{expectedDateLabel}</div>
            <div style={{ fontWeight: 500 }}>{formatDocumentDate(expectedDate)}</div>
          </div>
        )}
        {currencyCode && (
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Currency</div>
            <div style={{ fontWeight: 500 }}>{currencyCode}</div>
          </div>
        )}
        {referenceNumber && (
          <div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>Reference</div>
            <div style={{ fontWeight: 500 }}>{referenceNumber}</div>
          </div>
        )}
      </div>
    </div>
  );
}
