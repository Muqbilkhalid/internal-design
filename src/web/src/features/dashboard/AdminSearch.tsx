import { useState } from 'react';
import type { FormEvent, ReactNode } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Search } from 'lucide-react';
import { Button, Input } from '../../shared/ui';
import { LoadState, PageHeader, useLoad } from '../admin/ui';
import { SEARCH_MAX, SEARCH_MIN, adminSearch } from './dashboardApi';
import { Section } from './parts';

/** True when the text is long enough for `GET /admin/search` (2 to 100 characters). */
export const searchable = (q: string) => q.trim().length >= SEARCH_MIN && q.trim().length <= SEARCH_MAX;

/** The admin's header box: Enter opens the results page. */
export function AdminSearchBox() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const [q, setQ] = useState('');
  const submit = (e: FormEvent) => {
    e.preventDefault();
    if (searchable(q)) navigate(`/admin/search?q=${encodeURIComponent(q.trim())}`);
  };
  return (
    <form onSubmit={submit} role="search" className="flex min-w-0 items-center gap-1" aria-label={t('search.label')}>
      <Input
        type="search"
        value={q}
        maxLength={SEARCH_MAX}
        onChange={(e) => setQ(e.target.value)}
        placeholder={t('search.placeholder')}
        aria-label={t('search.label')}
        className="h-9 w-32 min-w-0 sm:w-40 md:w-64"
      />
      <Button type="submit" variant="tertiary" size="sm" aria-label={t('search.go')}>
        <Search size={16} aria-hidden="true" />
      </Button>
    </form>
  );
}

function Hit({ to, children, meta }: { to: string; children: ReactNode; meta?: ReactNode }) {
  return (
    <li>
      <Link to={to} className="flex flex-wrap items-center justify-between gap-2 px-3 py-2 hover:bg-subtle">
        <span>{children}</span>
        <span className="text-xs text-fg-secondary">{meta}</span>
      </Link>
    </li>
  );
}
const List = ({ children }: { children: ReactNode }) => (
  <ul className="divide-y divide-line rounded-md border border-line bg-surface">{children}</ul>
);

/** /admin/search?q=: projects, services, clients, freelancers (at most 10 each; drafts are never found). */
export default function AdminSearchPage() {
  const { t } = useTranslation();
  const [params, setParams] = useSearchParams();
  const q = (params.get('q') ?? '').trim();
  const [text, setText] = useState(q);
  const ok = searchable(q);
  const { data, error, loading, reload } = useLoad(() => (ok ? adminSearch(q) : Promise.resolve(null)), q);
  const submit = (e: FormEvent) => {
    e.preventDefault();
    if (searchable(text)) setParams({ q: text.trim() });
  };
  const total = data ? data.projects.length + data.services.length + data.clients.length + data.freelancers.length : 0;
  const status = (s: string) => t(`status.service.${s}`, { defaultValue: s });
  const account = (s: string) => t(`admin.status.${s}`, { defaultValue: s });

  return (
    <div>
      <PageHeader title={t('search.title')} />
      <form onSubmit={submit} className="mb-4 flex gap-2" role="search">
        <Input value={text} maxLength={SEARCH_MAX} onChange={(e) => setText(e.target.value)} placeholder={t('search.hint')} aria-label={t('search.label')} />
        <Button type="submit" variant="secondary" disabled={!searchable(text)}>{t('search.go')}</Button>
      </form>
      {!ok ? (
        <p className="text-fg-secondary">{q ? t('search.tooShort', { min: SEARCH_MIN }) : t('search.hint')}</p>
      ) : (
        <LoadState loading={loading} error={error} onRetry={reload}>
          {data && total === 0 && <p className="text-fg-secondary">{t('search.none', { q })}</p>}
          {data && data.projects.length > 0 && (
            <Section title={t('search.projects')}>
              <List>
                {data.projects.map((p) => (
                  <Hit key={p.id} to={`/admin/queue?q=${encodeURIComponent(p.reference)}`} meta={t(`status.project.${p.status}`, { defaultValue: p.status })}>
                    <span dir="auto" className="font-medium">{p.title}</span> <span dir="ltr" className="text-fg-secondary">{p.reference}</span>
                  </Hit>
                ))}
              </List>
            </Section>
          )}
          {data && data.services.length > 0 && (
            <Section title={t('search.services')}>
              <List>
                {data.services.map((s) => (
                  <Hit key={s.id} to={`/admin/services/${s.id}`} meta={status(s.status)}>
                    <span dir="ltr" className="font-medium">{s.reference}</span> <span dir="ltr" className="text-fg-secondary">{s.projectReference}</span>
                  </Hit>
                ))}
              </List>
            </Section>
          )}
          {data && data.clients.length > 0 && (
            <Section title={t('search.clients')}>
              <List>
                {data.clients.map((c) => (
                  <Hit key={c.id} to={`/admin/clients/${c.id}`} meta={account(c.status)}>
                    <span dir="auto">{c.fullName}</span>
                  </Hit>
                ))}
              </List>
            </Section>
          )}
          {data && data.freelancers.length > 0 && (
            <Section title={t('search.freelancers')}>
              <List>
                {data.freelancers.map((f) => (
                  <Hit key={f.id} to={`/admin/freelancers/${f.id}`} meta={account(f.status)}>
                    <span dir="auto">{f.fullName}</span>
                  </Hit>
                ))}
              </List>
            </Section>
          )}
        </LoadState>
      )}
    </div>
  );
}
