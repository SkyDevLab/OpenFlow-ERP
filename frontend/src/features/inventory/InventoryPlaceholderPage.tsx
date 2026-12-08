import { PageHeader } from '../../components/PageHeader';

export interface InventoryPlaceholderPageProps {
  title: string;
  description: string;
  requiredPermission: string;
  apiEndpoint: string;
}

export function InventoryPlaceholderPage({
  title,
  description,
  requiredPermission,
  apiEndpoint
}: InventoryPlaceholderPageProps) {
  return (
    <div>
      <PageHeader title={title} subtitle={description} />
      <div className="card">
        <p style={{ margin: '0 0 12px' }}>
          This view is a Milestone 5.0 navigation placeholder. Full data tables and operational forms will be
          implemented in the Inventory UI milestone.
        </p>
        <div style={{ display: 'flex', gap: 12, flexWrap: 'wrap', fontSize: 13 }}>
          <span className="badge">Permission: {requiredPermission}</span>
          <span className="badge">API: {apiEndpoint}</span>
        </div>
      </div>
    </div>
  );
}
