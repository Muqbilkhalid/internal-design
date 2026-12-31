import { useState } from 'react';
import type { FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Field, Input } from '../../shared/ui';
import { adminErrorMessage, fieldMessages } from '../../shared/lib/errors';
import { emailRule, fullNameRule, normalizeSaudiMobile } from '../auth/validation';
import { USER_STATUSES, inviteAdmin, listAdmins } from './adminService';
import { LoadState, Modal, PageHeader, Pager, Select, SelectField, StatusBadge, Table, Td, Th, formatDate, useLoad } from './ui';
import { UserActions } from './UserActions';
import { LockBadge, LockedFilter } from './LockInfo';

function InviteDialog({ onClose, onDone }: { onClose: () => void; onDone: () => void }) {
  const { t } = useTranslation();
  const [form, setForm] = useState({ fullName: '', email: '', mobile: '', lang: 'AR' });
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function submit(ev: FormEvent) {
    ev.preventDefault();
    const e: Record<string, string> = {};
    const n = fullNameRule(t).safeParse(form.fullName);
    if (!n.success) e.fullName = n.error.issues[0].message;
    const m = emailRule(t).safeParse(form.email);
    if (!m.success) e.email = m.error.issues[0].message;
    if (form.mobile.trim() && !normalizeSaudiMobile(form.mobile)) e.mobile = t('fieldErrors.invalid_saudi_mobile');
    setErrors(e);
    setFormError(null);
    if (Object.keys(e).length > 0) return;
    setBusy(true);
    try {
      await inviteAdmin({
        fullName: form.fullName.trim(),
        email: form.email.trim(),
        mobile: form.mobile.trim() ? normalizeSaudiMobile(form.mobile) : null,
        preferredLanguage: form.lang,
      });
      onDone();
      onClose();
    } catch (err) {
      const placed = fieldMessages(err, t, ['fullName', 'email', 'mobile']);
      if (placed) setErrors(placed);
      else setFormError(adminErrorMessage(err, t));
      setBusy(false);
    }
  }

  return (
    <Modal title={t('admin.admins.inviteTitle')} onClose={onClose}>
      <form onSubmit={(e) => void submit(e)} noValidate className="flex flex-col gap-3">
        {formError && <Alert variant="error">{formError}</Alert>}
        <Field label={t('auth.fullName')} error={errors.fullName}>
          <Input value={form.fullName} onChange={(e) => setForm({ ...form, fullName: e.target.value })} />
        </Field>
        <Field label={t('auth.email')} error={errors.email}>
          <Input type="email" ltr value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} />
        </Field>
        <Field label={t('auth.mobile')} error={errors.mobile}>
          <Input type="tel" ltr value={form.mobile} onChange={(e) => setForm({ ...form, mobile: e.target.value })} />
        </Field>
        <Field label={t('auth.language')}>
          <Select value={form.lang} onChange={(e) => setForm({ ...form, lang: e.target.value })}>
            <option value="AR">{t('auth.languageAr')}</option>
            <option value="EN">{t('auth.languageEn')}</option>
          </Select>
        </Field>
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose} disabled={busy}>
            {t('account.cancel')}
          </Button>
          <Button type="submit" loading={busy}>
            {t('admin.admins.invite')}
          </Button>
        </div>
      </form>
    </Modal>
  );
}

/** /admin/admins: list with filters, invite, deactivate / reactivate, resend invitation. */
export default function AdminsPage() {
  const { t, i18n } = useTranslation();
  const [filters, setFilters] = useState({ status: '', locked: '', q: '', page: 1 });
  const [search, setSearch] = useState('');
  const [inviting, setInviting] = useState(false);
  const [invited, setInvited] = useState(false);
  const { data, error, loading, reload } = useLoad(() => listAdmins(filters), JSON.stringify(filters));

  return (
    <div>
      <PageHeader title={t('admin.admins.title')} actions={<Button onClick={() => setInviting(true)}>{t('admin.admins.invite')}</Button>} />
      {invited && (
        <div className="mb-3">
          <Alert variant="success">{t('admin.admins.invited')}</Alert>
        </div>
      )}
      <form
        role="search"
        className="mb-4 grid gap-3 md:grid-cols-3"
        onSubmit={(e) => {
          e.preventDefault();
          setFilters({ ...filters, q: search, page: 1 });
        }}
      >
        <Field label={t('admin.search')}>
          <Input value={search} onChange={(e) => setSearch(e.target.value)} />
        </Field>
        <SelectField label={t('admin.statusLabel')} value={filters.status} onChange={(e) => setFilters({ ...filters, status: e.target.value, page: 1 })}>
          <option value="">{t('admin.all')}</option>
          {USER_STATUSES.map((s) => (
            <option key={s} value={s}>
              {t(`admin.status.${s}`)}
            </option>
          ))}
        </SelectField>
        <LockedFilter value={filters.locked} onChange={(locked) => setFilters({ ...filters, locked, page: 1 })} />
        <div className="flex items-end">
          <Button type="submit" variant="secondary">
            {t('admin.searchButton')}
          </Button>
        </div>
      </form>
      <LoadState loading={loading} error={error} onRetry={reload}>
        {data && (
          <>
            <Table isEmpty={data.items.length === 0} empty={t('admin.admins.empty')}>
              <thead>
                <tr>
                  <Th>{t('admin.name')}</Th>
                  <Th>{t('admin.contact')}</Th>
                  <Th>{t('admin.statusLabel')}</Th>
                  <Th>{t('admin.lastSignIn')}</Th>
                  <Th />
                </tr>
              </thead>
              <tbody>
                {data.items.map((a) => (
                  <tr key={a.id}>
                    <Td>{a.fullName}</Td>
                    <Td ltr>
                      {a.email}
                      {a.mobile && <div>{a.mobile}</div>}
                    </Td>
                    <Td>
                      <StatusBadge status={a.status} />
                      <div>
                        <LockBadge user={a} />
                      </div>
                    </Td>
                    <Td>{formatDate(a.lastSignInAt, i18n.language)}</Td>
                    <Td>
                      <UserActions kind="admins" user={a} onChanged={reload} />
                    </Td>
                  </tr>
                ))}
              </tbody>
            </Table>
            <Pager page={filters.page} total={data.total} onPage={(page) => setFilters({ ...filters, page })} />
          </>
        )}
      </LoadState>
      {inviting && (
        <InviteDialog
          onClose={() => setInviting(false)}
          onDone={() => {
            setInvited(true);
            reload();
          }}
        />
      )}
    </div>
  );
}
