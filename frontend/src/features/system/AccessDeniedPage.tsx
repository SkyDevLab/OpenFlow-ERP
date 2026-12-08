import { Link } from 'react-router-dom';
import { PageHeader } from '../../components/PageHeader';

export function AccessDeniedPage() {
  return (
    <div>
      <PageHeader
        title="Access Denied"
        subtitle="Your account does not have permission to view this resource."
      />
      <div className="card">
        <p style={{ margin: '0 0 12px', color: 'var(--color-text-muted)' }}>
          Contact an administrator if you require additional role permissions.
        </p>
        <Link to="/" className="btn">
          Return to Dashboard
        </Link>
      </div>
    </div>
  );
}
