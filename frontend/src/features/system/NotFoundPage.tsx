import { Link } from 'react-router-dom';
import { PageHeader } from '../../components/PageHeader';

export function NotFoundPage() {
  return (
    <div style={{ padding: 24 }}>
      <PageHeader title="Page Not Found" subtitle="The requested route does not exist." />
      <div className="card">
        <Link to="/" className="btn">
          Return to Dashboard
        </Link>
      </div>
    </div>
  );
}
