import { Link } from 'react-router';
import { useTranslation } from 'react-i18next';
import { formatNumber } from '../../shared/lib/i18n';
import { LoadState, Table, Td, Th, useLoad } from '../admin/ui';
import { adminNav } from '../admin/adminNav';
import { Card } from '../../shared/ui';
import { getAdminDashboard, getClientDashboard, getFreelancerDashboard } from './dashboardApi';
import { Section, ServiceRows, Tile, TileGrid } from './parts';

const STATUS_ORDER = [
  'SUBMITTED', 'PENDING_ACCEPTANCE', 'PENDING_CLIENT_APPROVAL', 'IN_PROGRESS', 'AWAITING_CLIENT', 'DELIVERED', 'REVISION', 'ON_HOLD', 'COMPLETED', 'CANCELLED',
];

/** Messages waiting for the user: a card to the chats with unread messages. */
function UnreadTile({ to, value }: { to: string; value: number | string }) {
  const { t } = useTranslation();
  return <Tile to={to} label={t('dash.unreadMessages')} value={value} warn />;
}

/** /admin: tiles that open the filtered queue, services by status, oldest items, workload. */
export function AdminDashboard() {
  const { t } = useTranslation();
  const { data, error, loading, reload } = useLoad(getAdminDashboard, 'admin');
  return (
    <div>
      <h1 className="mb-4 text-2xl font-semibold">{t('home.admin')}</h1>
      <LoadState loading={loading} error={error} onRetry={reload}>
        {data && (
          <>
            <TileGrid>
              <Tile to="/admin/queue?status=SUBMITTED" label={t('dash.admin.submittedWaiting')} value={data.tiles.submittedWaiting} warn />
              <Tile to="/admin/queue?status=PENDING_ACCEPTANCE&reminderDue=true" label={t('dash.admin.offers48')} value={data.tiles.offersOlderThan48h} warn />
              <Tile to="/admin/queue?revisionLimit=true" label={t('dash.admin.revisionLimit')} value={data.tiles.revisionLimitCases} warn />
              <Tile to="/admin/queue?status=AWAITING_CLIENT" label={t('dash.admin.inactiveClients')} value={data.tiles.clientsInactiveOver3Days} warn />
              <Tile to="/admin/queue?status=ON_HOLD" label={t('dash.admin.onHold')} value={data.tiles.onHold} />
              <Tile to="/admin/queue?status=PENDING_CLIENT_APPROVAL" label={t('dash.admin.handover')} value={data.tiles.pendingHandoverApprovals} />
              <UnreadTile to="/admin/queue" value={data.unreadMessages} />
            </TileGrid>

            <Section title={t('dash.admin.byStatus')}>
              <div className="flex flex-wrap gap-2" data-testid="by-status">
                {STATUS_ORDER.filter((s) => s in data.servicesByStatus).map((s) => (
                  <Link key={s} to={`/admin/queue?status=${s}`} className="rounded-md border border-line bg-surface px-3 py-1.5 text-sm hover:bg-subtle">
                    {t(`status.service.${s}`)} <strong>{formatNumber(Number(data.servicesByStatus[s]))}</strong>
                  </Link>
                ))}
              </div>
            </Section>

            <Section
              title={t('dash.admin.queue')}
              more={<Link className="text-sm text-primary underline" to="/admin/queue?status=SUBMITTED">{t('dash.viewAll')}</Link>}
            >
              <ServiceRows items={data.oldestSubmitted} href={(s) => `/admin/services/${s.id}`} empty={t('dash.admin.queueEmpty')} />
            </Section>
            <Section
              title={t('dash.admin.offers48')}
              more={<Link className="text-sm text-primary underline" to="/admin/queue?status=PENDING_ACCEPTANCE&reminderDue=true">{t('dash.viewAll')}</Link>}
            >
              <ServiceRows items={data.offersOlderThan48h} href={(s) => `/admin/services/${s.id}`} empty={t('dash.none')} />
            </Section>
            <Section
              title={t('dash.admin.revisionLimit')}
              more={<Link className="text-sm text-primary underline" to="/admin/queue?revisionLimit=true">{t('dash.viewAll')}</Link>}
            >
              <ServiceRows items={data.revisionLimitCases} href={(s) => `/admin/services/${s.id}`} empty={t('dash.none')} />
            </Section>

            <Section title={t('dash.admin.workload')} hint={t('dash.admin.workloadHint')}>
              <Table isEmpty={data.workload.length === 0} empty={t('dash.none')}>
                <thead>
                  <tr>
                    <Th>{t('dash.admin.freelancer')}</Th>
                    <Th>{t('dash.admin.roles')}</Th>
                    <Th>{t('dash.admin.active')}</Th>
                    <Th>{t('dash.admin.pending')}</Th>
                    <Th>{t('dash.admin.rating')}</Th>
                  </tr>
                </thead>
                <tbody>
                  {data.workload.map((w) => (
                    <tr key={w.freelancerId}>
                      <Td>
                        <Link className="underline" dir="auto" to={`/admin/freelancers/${w.freelancerId}`}>{w.displayName}</Link>
                      </Td>
                      <Td>{w.workRoles.map((r) => t(`admin.workRole.${r}`, r)).join(' / ')}</Td>
                      <Td>
                        <Link className="text-primary underline" to={`/admin/queue?freelancer=${w.freelancerId}`}>{formatNumber(Number(w.active))}</Link>
                      </Td>
                      <Td>{formatNumber(Number(w.pendingOffers))}</Td>
                      <Td>
                        {w.averageRating == null || Number(w.ratingsCount) === 0
                          ? '—'
                          : `${formatNumber(Number(Number(w.averageRating).toFixed(1)))} (${formatNumber(Number(w.ratingsCount))})`}
                      </Td>
                    </tr>
                  ))}
                </tbody>
              </Table>
            </Section>

            <Section title={t('dash.admin.sections')}>
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-3 [&>*]:min-w-0">
                {adminNav.map((n) => (
                  <Link key={n.to} to={n.to} className="block">
                    <Card className="h-full hover:bg-subtle">
                      <h3 className="font-semibold text-primary">{t(`admin.nav.${n.key}`)}</h3>
                      <p className="text-sm text-fg-secondary">{t(`admin.navHint.${n.key}`)}</p>
                    </Card>
                  </Link>
                ))}
              </div>
            </Section>
          </>
        )}
      </LoadState>
    </div>
  );
}

/** /freelancer: offers, active work, waiting for the client, completed. No ratings anywhere (DA-06). */
export function FreelancerDashboard() {
  const { t } = useTranslation();
  const { data, error, loading, reload } = useLoad(getFreelancerDashboard, 'freelancer');
  return (
    <div>
      <h1 className="mb-4 text-2xl font-semibold">{t('home.freelancer')}</h1>
      <LoadState loading={loading} error={error} onRetry={reload}>
        {data && (
          <>
            <TileGrid>
              <Tile to="/freelancer/offers" label={t('dash.freelancer.offers')} value={data.counts.pendingOffers} warn />
              <Tile to="/freelancer/work?tab=active" label={t('dash.freelancer.active')} value={data.counts.active} />
              <Tile to="/freelancer/work?tab=active&status=AWAITING_CLIENT" label={t('dash.freelancer.waiting')} value={data.counts.awaitingClient} />
              <Tile to="/freelancer/work?tab=completed" label={t('dash.freelancer.completed')} value={data.counts.completed} />
              <Tile to="/freelancer/work?tab=completed" label={t('dash.freelancer.completedMonth')} value={data.counts.completedThisMonth} />
              <UnreadTile to="/freelancer/projects?unread=true" value={data.unreadMessages} />
            </TileGrid>
            <Section title={t('dash.freelancer.offers')} more={<Link className="text-sm text-primary underline" to="/freelancer/offers">{t('dash.viewAll')}</Link>}>
              <ServiceRows items={data.pendingOffers} href={(s) => `/freelancer/offers/${s.id}`} empty={t('dash.freelancer.noOffers')} />
            </Section>
            <Section title={t('dash.freelancer.needsAction')} more={<Link className="text-sm text-primary underline" to="/freelancer/work?tab=active">{t('dash.viewAll')}</Link>}>
              <ServiceRows items={data.needsMyAction} href={(s) => `/freelancer/work/${s.id}`} empty={t('dash.none')} />
            </Section>
            <Section title={t('dash.freelancer.waiting')} more={<Link className="text-sm text-primary underline" to="/freelancer/work?tab=active&status=AWAITING_CLIENT">{t('dash.viewAll')}</Link>}>
              <ServiceRows items={data.waitingOnClient} href={(s) => `/freelancer/work/${s.id}`} empty={t('dash.none')} />
            </Section>
          </>
        )}
      </LoadState>
    </div>
  );
}

/** /client: needs my action, drafts, to rate, counters by project status. */
export function ClientDashboard() {
  const { t } = useTranslation();
  const { data, error, loading, reload } = useLoad(getClientDashboard, 'client');
  const svc = (s: { projectId: string; id: string }) => `/client/projects/${s.projectId}/services/${s.id}`;
  return (
    <div>
      <h1 className="mb-4 text-2xl font-semibold">{t('home.client')}</h1>
      <LoadState loading={loading} error={error} onRetry={reload}>
        {data && (
          <>
            <TileGrid>
              <Tile to="/client/projects?status=ACTIVE" label={t('dash.client.activeProjects')} value={data.counts.activeProjects} />
              <Tile to="/client/projects?serviceStatus=IN_PROGRESS" label={t('dash.client.inProgress')} value={data.counts.servicesInProgress} />
              <Tile
                to="/client/projects?serviceStatus=AWAITING_CLIENT,DELIVERED,PENDING_CLIENT_APPROVAL"
                label={t('dash.client.awaitingMe')}
                value={data.servicesAwaitingClient}
                warn
              />
              <Tile to="/client/projects?serviceStatus=COMPLETED" label={t('dash.client.completed')} value={data.counts.completedServices} />
              <UnreadTile to="/client/projects?unread=true" value={data.unreadMessages} />
            </TileGrid>
            <Section title={t('dash.client.byStatus')}>
              <div className="flex flex-wrap gap-2" data-testid="projects-by-status">
                {(['DRAFT', 'ACTIVE', 'COMPLETED', 'CANCELLED'] as const).map((s) => (
                  <Link key={s} to={`/client/projects?status=${s}`} className="rounded-md border border-line bg-surface px-3 py-1.5 text-sm hover:bg-subtle">
                    {t(`list.tabs.${s}`)} <strong>{formatNumber(Number(data.projectsByStatus[s] ?? 0))}</strong>
                  </Link>
                ))}
              </div>
            </Section>
            <Section title={t('dash.client.needsAction')}>
              <ServiceRows items={data.needsMyAction} href={svc} empty={t('dash.client.nothingToDo')} />
            </Section>
            <Section title={t('dash.client.drafts')} more={<Link className="text-sm text-primary underline" to="/client/projects?status=DRAFT">{t('dash.viewAll')}</Link>}>
              {data.drafts.length === 0 ? (
                <p className="rounded-md border border-line bg-surface p-3 text-sm text-fg-secondary">{t('dash.none')}</p>
              ) : (
                <ul className="divide-y divide-line rounded-md border border-line bg-surface">
                  {data.drafts.map((d) => (
                    <li key={d.projectId}>
                      <Link to={`/client/projects/${d.projectId}/wizard/1`} className="flex justify-between gap-2 px-3 py-2 hover:bg-subtle">
                        <span dir="auto">{d.title || t('list.untitled')}</span>
                        <span className="text-xs text-fg-secondary">{t('dash.client.steps', { done: Number(d.completedSteps), total: 5 })}</span>
                      </Link>
                    </li>
                  ))}
                </ul>
              )}
            </Section>
            <Section title={t('dash.client.toRate')}>
              <ServiceRows items={data.toRate} href={svc} empty={t('dash.none')} />
            </Section>
          </>
        )}
      </LoadState>
    </div>
  );
}
