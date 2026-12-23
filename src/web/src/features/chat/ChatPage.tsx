import { useEffect, useState } from 'react';
import { Link, useParams, useSearchParams } from 'react-router';
import { useTranslation } from 'react-i18next';
import { useAuth } from '../auth/AuthContext';
import type { Role } from '../auth/roles';
import { getProject } from '../projects/api/projectsApi';
import { PageHeader } from '../admin/ui';
import { ChatPanel } from './ChatPanel';

/** Where "back to the project" goes for each role (admins have no project page: they come from a service). */
const backTo = (role: Role, projectId: string, backServiceId: string | null): string | null =>
  role === 'client' ? `/client/projects/${projectId}`
  : role === 'freelancer' ? `/freelancer/projects/${projectId}`
  : backServiceId ? `/admin/services/${backServiceId}` : '/admin/queue';

/** `/{role}/projects/:projectId/chat` for all three roles. An optional `?service=` keeps the admin's way back. */
function makeChatPage(role: Role) {
  return function ChatPage() {
    const { projectId = '' } = useParams();
    const { t } = useTranslation();
    const { user } = useAuth();
    const [title, setTitle] = useState<string | null>(null);
    const [reference, setReference] = useState<string | null>(null);
    const [search] = useSearchParams();
    const backService = search.get('service');
    useEffect(() => {
      let alive = true;
      getProject(projectId).then(
        (p) => {
          if (!alive) return;
          setTitle(p.title);
          setReference(p.reference);
        },
        () => undefined, // no access: the panel shows the reason
      );
      return () => {
        alive = false;
      };
    }, [projectId]);
    const back = backTo(role, projectId, backService);
    return (
      <div className="flex flex-col gap-4">
        {back && (
          <p className="text-sm text-fg-secondary">
            <Link to={back} className="underline">{title ?? t('chat.backToProject')}</Link> › {t('chat.title')}
          </p>
        )}
        <PageHeader title={t('chat.title')} />
        {reference && (
          <p className="text-sm text-fg-secondary">
            {title} · <span dir="ltr">{reference}</span>
          </p>
        )}
        <ChatPanel key={projectId} projectId={projectId} role={role} myId={user?.id} />
      </div>
    );
  };
}

export const ClientChatPage = makeChatPage('client');
export const FreelancerChatPage = makeChatPage('freelancer');
export const AdminChatPage = makeChatPage('admin');

export default ClientChatPage;
