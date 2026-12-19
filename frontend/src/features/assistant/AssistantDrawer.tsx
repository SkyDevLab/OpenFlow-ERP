import { useEffect } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { AssistantConversation } from './AssistantConversation';

export interface AssistantDrawerProps {
  isOpen: boolean;
  onClose: () => void;
}

export function AssistantDrawer({ isOpen, onClose }: AssistantDrawerProps) {
  const navigate = useNavigate();

  useEffect(() => {
    if (!isOpen) {
      return;
    }

    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        onClose();
      }
    };

    window.addEventListener('keydown', handleKeyDown);
    return () => window.removeEventListener('keydown', handleKeyDown);
  }, [isOpen, onClose]);

  if (!isOpen) {
    return null;
  }

  const handleNavigate = (url: string) => {
    navigate(url);
    onClose();
  };

  return (
    <div className="assistant-drawer-root" role="presentation">
      <div
        className="assistant-drawer-backdrop"
        onClick={onClose}
        aria-hidden="true"
      />
      <aside
        className="assistant-drawer-panel"
        role="dialog"
        aria-modal="true"
        aria-label="OpenFlow AI Assistant"
      >
        <div className="assistant-drawer-header">
          <div className="assistant-drawer-title">OpenFlow AI Assistant</div>
          <div className="assistant-drawer-actions">
            <Link
              to="/assistant"
              className="btn assistant-drawer-fullpage-link"
              onClick={onClose}
            >
              Open Full Page
            </Link>
            <button
              type="button"
              className="topbar-icon-btn"
              onClick={onClose}
              aria-label="Close assistant drawer"
              title="Close (Esc)"
              style={{ fontSize: 18, lineHeight: 1 }}
            >
              ×
            </button>
          </div>
        </div>
        <div className="assistant-drawer-body">
          <AssistantConversation compact onNavigate={handleNavigate} />
        </div>
      </aside>
    </div>
  );
}
