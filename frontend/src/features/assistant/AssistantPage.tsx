import { PageHeader } from '../../components/PageHeader';
import { AssistantConversation } from './AssistantConversation';

export function AssistantPage() {
  return (
    <div
      style={{
        display: 'flex',
        flexDirection: 'column',
        gap: 16,
        minHeight: 'calc(100vh - 112px)'
      }}
    >
      <PageHeader
        title="OpenFlow AI Assistant"
        subtitle="Ask natural-language questions across your enabled ERP modules."
      />
      <AssistantConversation />
    </div>
  );
}
