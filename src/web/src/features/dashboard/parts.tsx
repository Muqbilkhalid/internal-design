import type { ReactNode } from 'react';
import { Link } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Card } from '../../shared/ui';
import { formatNumber, toLanguage } from '../../shared/lib/i18n';
import { formatDate } from '../admin/ui';
import type { ServiceSummary } from '../projects/api/projectsApi';
import { ServiceStatusBadge } from '../projects/components/StatusBadge';
import { serviceName } from '../freelancer/rules';

/** A counter card; the whole card links to the list it counts. */
export function Tile({ to, label, value, warn }: { to: string; label: string; value: number | string; warn?: boolean }) {
  const n = Number(value);
  return (
    <Link to={to} className="block" data-testid="tile">
      <Card className="h-full hover:bg-subtle">
        <div className={`text-3xl font-semibold ${warn && n > 0 ? 'text-danger' : 'text-primary'}`}>{formatNumber(n)}</div>
        <div className="text-sm text-fg-secondary">{label}</div>
      </Card>
    </Link>
  );
}

export function TileGrid({ children }: { children: ReactNode }) {
  return <div className="mb-6 grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-3 [&>*]:min-w-0">{children}</div>;
}

export function Section({ title, hint, children, more }: { title: string; hint?: string; children: ReactNode; more?: ReactNode }) {
  return (
    <section className="mb-6 min-w-0">
      <div className="mb-2 flex items-baseline justify-between gap-2">
        <h2 className="text-lg font-semibold">{title}</h2>
        {more}
      </div>
      {hint && <p className="mb-2 text-sm text-fg-secondary">{hint}</p>}
      {children}
    </section>
  );
}

/** The services of a dashboard list: name, project, status; each row opens the service. */
export function ServiceRows({ items, href, empty }: { items: ServiceSummary[]; href: (s: ServiceSummary) => string; empty: string }) {
  const { i18n } = useTranslation();
  const lng = toLanguage(i18n.language);
  if (items.length === 0) return <p className="rounded-md border border-line bg-surface p-3 text-sm text-fg-secondary">{empty}</p>;
  return (
    <ul className="divide-y divide-line rounded-md border border-line bg-surface">
      {items.map((s) => (
        <li key={s.id}>
          <Link to={href(s)} className="flex flex-wrap items-center justify-between gap-2 px-3 py-2 hover:bg-subtle">
            <span className="min-w-0 break-words">
              <span className="font-medium">{serviceName(s, lng)}</span>
              <span className="text-fg-secondary"> · </span>
              <span dir="auto" className="text-fg-secondary">{s.projectTitle}</span>
              <span dir="ltr" className="ms-2 text-xs text-fg-tertiary">{s.reference}</span>
            </span>
            <span className="flex items-center gap-2 text-xs text-fg-secondary">
              <ServiceStatusBadge status={s.status} handover={s.isHandoverOffer} />
              {formatDate(s.updatedAt, lng)}
            </span>
          </Link>
        </li>
      ))}
    </ul>
  );
}
