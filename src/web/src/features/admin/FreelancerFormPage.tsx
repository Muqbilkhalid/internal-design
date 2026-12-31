import { useState } from 'react';
import type { FormEvent, ReactNode } from 'react';
import { Link, useLocation, useNavigate, useParams } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Card, Field, Input } from '../../shared/ui';
import { adminErrorMessage, fieldMessages } from '../../shared/lib/errors';
import { emailRule, fullNameRule, normalizeSaudiMobile } from '../auth/validation';
import { loadChoices, createFreelancer, getFreelancer, updateFreelancer, WORK_ROLES } from './adminService';
import type { FreelancerDetail, FreelancerRequest, PublicLookup, PublicService } from './adminService';
import { LoadState, Select, StatusBadge, useLoad, useName } from './ui';
import { UserActions } from './UserActions';
import { LockBlock } from './LockInfo';

interface FormState {
  fullName: string;
  email: string;
  mobile: string;
  preferredLanguage: 'AR' | 'EN';
  bio: string;
  workRoles: string[];
  serviceIds: string[];
  cityIds: string[];
}
const blank: FormState = { fullName: '', email: '', mobile: '', preferredLanguage: 'AR', bio: '', workRoles: [], serviceIds: [], cityIds: [] };
const FIELDS = ['fullName', 'email', 'mobile', 'preferredLanguage', 'bio', 'workRoles', 'serviceIds', 'cityIds'] as const;
type Errors = Partial<Record<keyof FormState, string>>;

const fromDetail = (d: FreelancerDetail): FormState => ({
  fullName: d.fullName,
  email: d.email ?? '',
  mobile: d.mobile ?? '',
  preferredLanguage: d.preferredLanguage.toUpperCase() === 'EN' ? 'EN' : 'AR',
  bio: d.bio ?? '',
  workRoles: d.workRoles,
  serviceIds: d.services.map((s) => s.id),
  cityIds: d.cities.map((c) => c.id),
});

const toggle = (list: string[], v: string) => (list.includes(v) ? list.filter((x) => x !== v) : [...list, v]);
/** Designer holds design services, Implementer holds implementation services (else 422 service_role_mismatch). */
const roleOfType = (type: string) => (type === 'Design' ? 'Designer' : 'Implementer');

function CheckGroup({ legend, error, children }: { legend: string; error?: string; children: ReactNode }) {
  return (
    <fieldset className="flex flex-col gap-1">
      <legend className="mb-1 text-sm font-medium">{legend}</legend>
      <div className="grid gap-1 sm:grid-cols-2">{children}</div>
      {error && <p className="text-xs text-error">{error}</p>}
    </fieldset>
  );
}
const Check = ({ label, checked, onChange }: { label: string; checked: boolean; onChange: () => void }) => (
  <label className="flex items-center gap-2">
    <input type="checkbox" checked={checked} onChange={onChange} />
    {label}
  </label>
);

/** /admin/freelancers/new and /admin/freelancers/:id (create or edit; PUT sends every field). */
export default function FreelancerFormPage() {
  const { id } = useParams();
  const editing = Boolean(id);
  const { t } = useTranslation();
  const navigate = useNavigate();
  const location = useLocation();
  const name = useName();
  const choices = useLoad(loadChoices, 'choices');
  const detail = useLoad(() => (id ? getFreelancer(id) : Promise.resolve(null)), `freelancer:${id ?? ''}`);
  const [draft, setDraft] = useState<{ source: string; value: FormState } | null>(null);
  const [errors, setErrors] = useState<Errors>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [saved, setSaved] = useState(false);
  const justCreated = Boolean((location.state as { created?: boolean } | null)?.created);

  const loaded = detail.data === undefined ? null : detail.data;
  const source = loaded ? `${loaded.id}:${loaded.statusReason ?? ''}:${loaded.fullName}:${loaded.email}` : 'new';
  // The form starts from the loaded record; edits live in `draft` until the record is reloaded.
  const form: FormState = draft && draft.source === source ? draft.value : loaded ? fromDetail(loaded) : blank;
  const set = (patch: Partial<FormState>) => setDraft({ source, value: { ...form, ...patch } });

  const services: PublicService[] = choices.data?.services ?? [];
  const cities: PublicLookup[] = choices.data?.cities ?? [];
  const visibleServices = services.filter((s) => form.workRoles.includes(roleOfType(s.type)));

  function toggleRole(role: string) {
    const roles = toggle(form.workRoles, role);
    // Keep only services that still match a selected role.
    const keep = new Set(services.filter((s) => roles.includes(roleOfType(s.type))).map((s) => s.id));
    const known = new Set(services.map((s) => s.id));
    set({ workRoles: roles, serviceIds: form.serviceIds.filter((sid) => keep.has(sid) || !known.has(sid)) });
  }

  function validate(): Errors {
    const e: Errors = {};
    const nameCheck = fullNameRule(t).safeParse(form.fullName);
    if (!nameCheck.success) e.fullName = nameCheck.error.issues[0].message;
    const emailCheck = emailRule(t).safeParse(form.email);
    if (!emailCheck.success) e.email = emailCheck.error.issues[0].message;
    if (form.mobile.trim() && !normalizeSaudiMobile(form.mobile)) e.mobile = t('fieldErrors.invalid_saudi_mobile');
    if (form.workRoles.length === 0) e.workRoles = t('admin.freelancers.rolesRequired');
    if (form.serviceIds.length === 0) e.serviceIds = t('fieldErrors.at_least_one');
    if (form.cityIds.length === 0) e.cityIds = t('fieldErrors.at_least_one');
    if (form.bio.length > 2000) e.bio = t('fieldErrors.too_long');
    return e;
  }

  async function submit(ev: FormEvent) {
    ev.preventDefault();
    setSaved(false);
    setFormError(null);
    const found = validate();
    setErrors(found);
    if (Object.keys(found).length > 0) return;
    const body: FreelancerRequest = {
      fullName: form.fullName.trim(),
      email: form.email.trim(),
      mobile: form.mobile.trim() ? normalizeSaudiMobile(form.mobile) : null,
      preferredLanguage: form.preferredLanguage,
      bio: form.bio.trim() || null,
      cityIds: form.cityIds,
      workRoles: form.workRoles,
      serviceIds: form.serviceIds,
    };
    setBusy(true);
    try {
      if (id) {
        await updateFreelancer(id, body);
        setDraft(null);
        setSaved(true);
        detail.reload();
      } else {
        const created = await createFreelancer(body);
        void navigate(`/admin/freelancers/${created.id}`, { replace: true, state: { created: true } });
      }
    } catch (e) {
      const placed = fieldMessages(e, t, FIELDS);
      if (placed) setErrors(placed as Errors);
      else setFormError(adminErrorMessage(e, t));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="mx-auto flex max-w-3xl flex-col gap-4">
      <div className="flex items-center justify-between gap-2">
        <h1 className="text-2xl font-semibold">{editing ? t('admin.freelancers.editTitle') : t('admin.freelancers.newTitle')}</h1>
        <Button asChild variant="tertiary">
          <Link to="/admin/freelancers">{t('admin.back')}</Link>
        </Button>
      </div>
      <LoadState loading={detail.loading || choices.loading} error={detail.error ?? choices.error} onRetry={() => { detail.reload(); choices.reload(); }}>
        {loaded && (
          <Card className="flex flex-wrap items-center justify-between gap-3">
            <div className="flex items-center gap-2">
              <StatusBadge status={loaded.status} />
              {loaded.statusReason && <span className="text-sm text-fg-secondary">{loaded.statusReason}</span>}
            </div>
            <UserActions kind="freelancers" user={loaded} onChanged={detail.reload} />
          </Card>
        )}
        {loaded && <LockBlock user={loaded} />}
        <form onSubmit={(e) => void submit(e)} noValidate className="flex flex-col gap-4">
          <Card className="flex flex-col gap-4">
            {saved && <Alert variant="success">{t('admin.saved')}</Alert>}
            {!saved && justCreated && <Alert variant="success">{t('admin.freelancers.created')}</Alert>}
            {formError && <Alert variant="error">{formError}</Alert>}
            <Field label={t('auth.fullName')} error={errors.fullName}>
              <Input value={form.fullName} onChange={(e) => set({ fullName: e.target.value })} maxLength={200} />
            </Field>
            <div className="grid gap-4 md:grid-cols-2">
              <Field label={t('auth.email')} error={errors.email}>
                <Input type="email" ltr value={form.email} onChange={(e) => set({ email: e.target.value })} />
              </Field>
              <Field label={t('auth.mobile')} error={errors.mobile}>
                <Input type="tel" ltr value={form.mobile} onChange={(e) => set({ mobile: e.target.value })} placeholder="05xxxxxxxx" />
              </Field>
            </div>
            <Field label={t('auth.language')}>
              <Select value={form.preferredLanguage} onChange={(e) => set({ preferredLanguage: e.target.value === 'EN' ? 'EN' : 'AR' })}>
                <option value="AR">{t('auth.languageAr')}</option>
                <option value="EN">{t('auth.languageEn')}</option>
              </Select>
            </Field>
            <Field label={t('admin.freelancers.bio')} error={errors.bio}>
              <textarea
                className="min-h-24 w-full rounded-md border border-line-strong bg-surface p-2"
                value={form.bio}
                maxLength={2000}
                onChange={(e) => set({ bio: e.target.value })}
              />
            </Field>
            <CheckGroup legend={t('admin.freelancers.workRole')} error={errors.workRoles}>
              {WORK_ROLES.map((r) => (
                <Check key={r} label={t(`admin.workRole.${r}`)} checked={form.workRoles.includes(r)} onChange={() => toggleRole(r)} />
              ))}
            </CheckGroup>
            <CheckGroup legend={t('admin.freelancers.services')} error={errors.serviceIds}>
              {visibleServices.length === 0 && <p className="text-sm text-fg-secondary">{t('admin.freelancers.servicesHint')}</p>}
              {visibleServices.map((s) => (
                <Check key={s.id} label={name(s)} checked={form.serviceIds.includes(s.id)} onChange={() => set({ serviceIds: toggle(form.serviceIds, s.id) })} />
              ))}
            </CheckGroup>
            <CheckGroup legend={t('admin.freelancers.cities')} error={errors.cityIds}>
              {cities.map((c) => (
                <Check key={c.id} label={name(c)} checked={form.cityIds.includes(c.id)} onChange={() => set({ cityIds: toggle(form.cityIds, c.id) })} />
              ))}
            </CheckGroup>
          </Card>
          <div className="flex justify-end">
            <Button type="submit" loading={busy}>
              {editing ? t('account.profile.save') : t('admin.freelancers.createAndInvite')}
            </Button>
          </div>
        </form>
      </LoadState>
    </div>
  );
}
