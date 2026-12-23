import { useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Card } from '../../shared/ui';
import { useToast } from '../../shared/ui/Toast';
import { toLanguage } from '../../shared/lib/i18n';
import { LoadState, PageHeader, useLoad } from '../admin/ui';
import { ServiceStatusBadge } from '../projects/components/StatusBadge';
import { loadOffer } from './api';
import type { OfferView } from './api';
import { AcceptDialog, DeclineDialog } from './OfferDialogs';
import { ProjectBrief } from './ProjectBrief';
import { canAccept, canDecline, offerAgeHours, serviceName, useAge } from './rules';

type Dialog = null | 'accept' | 'decline';

function Body({ v, reload }: { v: OfferView; reload: () => void }) {
  const { t, i18n } = useTranslation();
  const lng = toLanguage(i18n.language);
  const toast = useToast();
  const navigate = useNavigate();
  const age = useAge();
  const [dialog, setDialog] = useState<Dialog>(null);
  const [now] = useState(() => Date.now());
  const { service: s, project } = v;
  const name = serviceName(s, lng);
  const linked = s.linkedDesignServiceId ? project.services.find((x) => x.id === s.linkedDesignServiceId) : undefined;
  const conflict = (message: string) => {
    setDialog(null);
    toast.show(`${message} ${t('freelancer.reloaded')}`, 'error');
    reload();
  };
  const pending = s.status === 'PENDING_ACCEPTANCE';

  return (
    <div className="flex flex-col gap-4">
      <p className="text-sm text-fg-secondary">
        <Link to="/freelancer/offers" className="underline">{t('freelancer.offers.title')}</Link> › {name}
      </p>
      <PageHeader title={name} />
      <p className="flex flex-wrap items-center gap-2 text-sm text-fg-secondary">
        <ServiceStatusBadge status={s.status} handover={s.isHandoverOffer} />
        <span dir="ltr">{s.reference}</span>
        <span dir="auto">· {s.projectTitle}</span>
      </p>
      {s.isHandoverOffer && pending && <Alert variant="info">{t('freelancer.offer.handoverInfo')}</Alert>}
      <div className="grid gap-4 lg:grid-cols-[2fr_1fr]">
        <div className="flex flex-col gap-3">
          <ProjectBrief p={project} choices={v.choices} />
          {s.note && (
            <Card className="p-4">
              <h3 className="mb-1 font-semibold">{t('freelancer.offer.clientNote')}</h3>
              <p dir="auto" className="whitespace-pre-wrap text-sm">{s.note}</p>
            </Card>
          )}
          {linked && (
            <Card className="flex items-center justify-between gap-2 p-4 text-sm">
              <span>{t('detail.linkedDesign')}: {serviceName(linked, lng)}</span>
              <ServiceStatusBadge status={linked.status} />
            </Card>
          )}
        </div>
        <aside>
          <Card className="sticky top-4 flex flex-col gap-3 p-4">
            {pending ? (
              <>
                <h2 className="font-semibold">{t('freelancer.offer.question')}</h2>
                {canAccept(s) && <Button onClick={() => setDialog('accept')}>{t('freelancer.accept.action')}</Button>}
                {canDecline(s) && (
                  <Button variant="danger-outline" onClick={() => setDialog('decline')}>
                    {t('freelancer.decline.action')}
                  </Button>
                )}
                <p className="text-sm text-fg-secondary">{t('freelancer.offer.offeredAgo', { age: age(offerAgeHours(s, now)) })}</p>
              </>
            ) : s.status === 'PENDING_CLIENT_APPROVAL' ? (
              <p>{t('freelancer.offer.waitingClient')}</p>
            ) : (
              <>
                <p>{t('freelancer.offer.answered')}</p>
                <Button asChild variant="secondary">
                  <Link to={`/freelancer/work/${s.id}`}>{t('freelancer.work.open')}</Link>
                </Button>
              </>
            )}
          </Card>
        </aside>
      </div>
      {dialog === 'accept' && (
        <AcceptDialog
          service={s}
          serviceName={name}
          onClose={() => setDialog(null)}
          onConflict={conflict}
          onDone={(updated) => {
            setDialog(null);
            if (updated.status === 'PENDING_CLIENT_APPROVAL') {
              toast.show(t('freelancer.accept.doneHandover'), 'success');
              reload();
            } else {
              toast.show(t('freelancer.accept.done'), 'success');
              void navigate(`/freelancer/work/${s.id}`);
            }
          }}
        />
      )}
      {dialog === 'decline' && (
        <DeclineDialog
          service={s}
          serviceName={name}
          onClose={() => setDialog(null)}
          onConflict={conflict}
          onDone={() => {
            // The freelancer loses access at once (BR-18): go back to the list and do not fetch the service again.
            toast.show(t('freelancer.decline.done'), 'success');
            void navigate('/freelancer/offers', { replace: true });
          }}
        />
      )}
    </div>
  );
}

/** FW-03: one offer with the project brief, accept (confirm) and decline (reason 10-1000). */
export default function OfferDetailPage() {
  const { serviceId = '' } = useParams();
  const { t } = useTranslation();
  const { data, error, loading, reload } = useLoad(() => loadOffer(serviceId), serviceId);
  return (
    <LoadState loading={loading} error={error} onRetry={reload}>
      {data === null ? (
        <Alert variant="info">
          <p>{t('freelancer.offer.gone')}</p>
          <Link to="/freelancer/offers" className="underline">{t('freelancer.offer.backToList')}</Link>
        </Alert>
      ) : (
        data && <Body v={data} reload={reload} />
      )}
    </LoadState>
  );
}
