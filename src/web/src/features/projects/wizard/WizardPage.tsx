import { useMemo, useRef, useState } from 'react';
import { Link, useBlocker, useNavigate, useParams } from 'react-router';
import { useTranslation } from 'react-i18next';
import { ChevronLeft, ChevronRight } from 'lucide-react';
import clsx from 'clsx';
import { Alert, Button, Card, ModalOverlay } from '../../../shared/ui';
import { useToast } from '../../../shared/ui/Toast';
import { describeProblem } from '../../../shared/lib/apiProblem';
import { LoadState, useLoad } from '../../admin/ui';
import { createProject, getProject, loadWizardChoices, newIdempotencyKey, submitProject, updateProject } from '../api/projectsApi';
import type { ProjectDetail, WizardChoices } from '../api/projectsApi';
import { BudgetStep, NeedsStep, PropertyStep, SpacesStep } from './FormSteps';
import { ReferencesStep } from './ReferencesStep';
import { ReviewStep } from './ReviewStep';
import { ServicesStep, designProblems } from './ServicesStep';
import { STEPS, emptyForm, formFromProject, normalizeServerField, stepOfField, toRequest, validateForm } from './model';
import type { FormErrors, StepKey, WizardForm } from './model';

/** CW-03: `/client/projects/new` and `/client/projects/:projectId/wizard/:step`. */
export default function WizardPage() {
  const { projectId, step } = useParams();
  const choices = useLoad(loadWizardChoices, 'choices');
  const project = useLoad(() => (projectId ? getProject(projectId) : Promise.resolve(null)), projectId ?? 'new');
  return (
    <LoadState loading={choices.loading || project.loading} error={choices.error ?? project.error} onRetry={() => { choices.reload(); project.reload(); }}>
      {/* The loaded project must be the one in the URL: after the first save the route changes from /new to /:id, and
          for one render `useLoad` still holds the previous (null) result, which would start the form empty. */}
      {choices.data && project.data !== undefined && (projectId ? project.data?.id === projectId : project.data === null) && (
        <WizardBody key={projectId ?? 'new'} initial={project.data} choices={choices.data} stepIndex={Math.min(Math.max(Number(step ?? 1) || 1, 1), STEPS.length) - 1} />
      )}
    </LoadState>
  );
}

type SaveState = 'idle' | 'saving' | 'saved' | 'error';

function WizardBody({ initial, choices, stepIndex }: { initial: ProjectDetail | null; choices: WizardChoices; stepIndex: number }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const toast = useToast();
  const [project, setProject] = useState<ProjectDetail | null>(initial);
  const [form, setForm] = useState<WizardForm>(initial ? formFromProject(initial) : emptyForm());
  const [saved, setSaved] = useState(JSON.stringify(form));
  const [errors, setErrors] = useState<FormErrors>({});
  const [svcProblems, setSvcProblems] = useState<Record<string, string>>({});
  const [saveState, setSaveState] = useState<SaveState>('idle');
  const [savedAt, setSavedAt] = useState('');
  const [busy, setBusy] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [banner, setBanner] = useState('');
  const submitKey = useRef(newIdempotencyKey());
  const leaving = useRef(false);

  const dirty = JSON.stringify(form) !== saved;
  const blocker = useBlocker(({ nextLocation }) => dirty && !leaving.current && !nextLocation.pathname.includes('/wizard/') && !nextLocation.pathname.endsWith('/projects/new'));

  const key: StepKey = STEPS[stepIndex];
  const base = (id: string) => `/client/projects/${id}`;
  const go = (id: string, i: number) => navigate(`${base(id)}/wizard/${i + 1}`, { replace: false });

  const summary = useMemo(() => Object.keys(errors).filter((k) => stepOfField(k) !== key).map((k) => stepOfField(k)), [errors, key]);

  if (initial && initial.status !== 'DRAFT') {
    return (
      <Alert variant="warning">
        <p>{t('wizard.notDraft')}</p>
        <Link className="underline" to={base(initial.id)}>{t('wizard.openProject')}</Link>
      </Alert>
    );
  }

  /** Puts server field errors (400) on the form and returns the first step that has one. */
  const applyServer = (e: unknown): StepKey | null => {
    const p = describeProblem(e, t);
    if (p.kind !== 'validation' || Object.keys(p.fields).length === 0) {
      toast.show(p.message, 'error');
      return null;
    }
    const next: FormErrors = {};
    for (const [k, v] of Object.entries(p.fields)) next[normalizeServerField(k)] = v;
    setErrors(next);
    return stepOfField(Object.keys(next)[0]);
  };

  /** Creates or updates the draft with the whole form. Returns the saved project or null. */
  const save = async (forSubmit: boolean): Promise<ProjectDetail | null> => {
    const local = validateForm(form, forSubmit);
    setErrors(local);
    if (Object.keys(local).length > 0) return null;
    setSaveState('saving');
    try {
      const body = toRequest(form);
      const result = project ? await updateProject(project.id, body) : await createProject(body);
      setProject(result);
      setSaved(JSON.stringify(form));
      setSaveState('saved');
      setSavedAt(new Intl.DateTimeFormat('en-GB', { hour: '2-digit', minute: '2-digit' }).format(new Date()));
      return result;
    } catch (e) {
      setSaveState('error');
      applyServer(e);
      return null;
    }
  };

  const stepErrors = (all: FormErrors) => Object.fromEntries(Object.entries(all).filter(([k]) => stepOfField(k) === key));

  const next = async () => {
    setBanner('');
    if (key === 'services') {
      const p = problemsFor();
      if (Object.keys(p).length > 0) return;
    }
    if (['property', 'spaces', 'needs', 'budget'].includes(key)) {
      const here = stepErrors(validateForm(form, true));
      if (Object.keys(here).length > 0) return setErrors(here);
      const result = await save(false);
      if (!result) return;
      return go(result.id, stepIndex + 1);
    }
    if (project) go(project.id, stepIndex + 1);
  };

  const saveExit = async () => {
    if (dirty || !project) {
      const result = await save(false);
      if (!result) return;
    }
    leaving.current = true;
    navigate('/client/projects');
  };

  const problemsFor = (): Record<string, string> => {
    const p: Record<string, string> = project ? designProblems(project.services, choices.services, project.references) : {};
    if (!project || project.services.length === 0) p.none = 'needOne';
    setSvcProblems(p);
    return p;
  };

  const submit = async () => {
    setBanner('');
    const local = validateForm(form, true);
    const sp = problemsFor();
    setErrors(local);
    const firstForm = Object.keys(local)[0];
    if (firstForm) return go(project?.id ?? '', STEPS.indexOf(stepOfField(firstForm)));
    if (Object.keys(sp).length > 0) return go(project!.id, STEPS.indexOf('services'));
    setSubmitting(true);
    try {
      const result = dirty ? await save(true) : project;
      if (!result) return;
      await submitProject(result.id, submitKey.current);
      leaving.current = true;
      toast.show(t('wizard.review.submitted'), 'success');
      navigate(base(result.id));
    } catch (e) {
      // A network failure keeps the key (safe to repeat); any answer from the API means a new attempt needs a new key.
      if (!(e instanceof TypeError)) submitKey.current = newIdempotencyKey();
      const p = describeProblem(e, t);
      const target = p.kind === 'validation' ? applyServer(e) : null;
      if (p.kind !== 'validation') setBanner(p.message);
      if (target && project) go(project.id, STEPS.indexOf(target));
    } finally {
      setSubmitting(false);
    }
  };

  const here = stepErrors(errors);
  const stepProps = { form, setForm, errors: here, choices };
  const saveText = saveState === 'saving' ? t('wizard.saving') : saveState === 'saved' ? t('wizard.saved', { time: savedAt }) : saveState === 'error' ? t('wizard.notSaved') : '';

  return (
    <div>
      <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
        <Link to="/client/projects" className="text-sm text-primary underline">{t('wizard.back')}</Link>
        <h1 className="text-xl font-semibold" dir="auto">{project ? `${form.title || t('list.untitled')} · ${project.reference}` : t('wizard.newTitle')}</h1>
        <span role="status" className="text-sm text-fg-secondary">{saveText}</span>
      </div>
      <ol aria-label={t('wizard.stepsLabel')} className="mb-4 flex flex-wrap gap-1 text-sm">
        {STEPS.map((s, i) => {
          const hasError = Object.keys(errors).some((k) => stepOfField(k) === s);
          return (
            <li key={s}>
              <button
                type="button"
                disabled={!project && i > 0}
                aria-current={i === stepIndex ? 'step' : undefined}
                onClick={() => project && go(project.id, i)}
                className={clsx('rounded-md px-3 py-1.5', i === stepIndex ? 'bg-selected font-medium text-primary' : 'text-fg-secondary hover:bg-subtle', hasError && 'text-error')}
              >
                {i + 1}. {t(`wizard.steps.${s}`)}
              </button>
            </li>
          );
        })}
      </ol>
      {banner && <div className="mb-3"><Alert variant="error">{banner}</Alert></div>}
      {summary.length > 0 && (
        <div className="mb-3">
          <Alert variant="error">
            <p>{t('wizard.errorSummary')}</p>
            <ul>{[...new Set(summary)].map((s) => <li key={s}>{t(`wizard.steps.${s}`)}</li>)}</ul>
          </Alert>
        </div>
      )}
      <Card>
        <p className="mb-3 text-xs text-fg-tertiary">{t('wizard.stepOf', { n: stepIndex + 1, total: STEPS.length })}</p>
        {key === 'property' && <PropertyStep {...stepProps} />}
        {key === 'spaces' && <SpacesStep {...stepProps} />}
        {key === 'needs' && <NeedsStep {...stepProps} />}
        {key === 'budget' && <BudgetStep {...stepProps} />}
        {key === 'references' && project && (
          <ReferencesStep projectId={project.id} references={project.references} onBusyChange={setBusy} onChange={(update) => setProject((p) => (p ? { ...p, references: update(p.references) } : p))} />
        )}
        {key === 'services' && project && (
          <ServicesStep
            projectId={project.id}
            catalog={choices.services}
            services={project.services}
            references={project.references}
            problems={svcProblems}
            onBusyChange={setBusy}
            // Functional updates (UAT-08/09): two changes in a row must not overwrite each other with a stale `project`.
            onServices={(update) => { setSvcProblems({}); setProject((p) => (p ? { ...p, services: update(p.services) } : p)); }}
            onReferences={(update) => setProject((p) => (p ? { ...p, references: update(p.references) } : p))}
          />
        )}
        {key === 'review' && project && <ReviewStep form={form} project={project} choices={choices} errors={errors} onEdit={(s) => go(project.id, STEPS.indexOf(s))} />}
        {svcProblems.none && key === 'services' && <p role="alert" className="mt-2 text-sm text-error">{t('wizard.services.needOne')}</p>}
        {busy && <p className="mt-2 text-sm text-fg-secondary">{t('wizard.references.uploadsBusy')}</p>}
      </Card>
      <div className="mt-4 flex flex-wrap items-center justify-between gap-2">
        <Button type="button" variant="tertiary" disabled={stepIndex === 0 || !project} onClick={() => project && go(project.id, stepIndex - 1)} icon={<ChevronLeft size={18} className="rtl:rotate-180" aria-hidden="true" />}>
          {t('wizard.previous')}
        </Button>
        <div className="flex gap-2">
          <Button type="button" variant="secondary" disabled={busy || saveState === 'saving' || submitting} onClick={() => void saveExit()}>{t('wizard.saveExit')}</Button>
          {key === 'review' ? (
            <Button type="button" loading={submitting} disabled={busy || submitting} onClick={() => void submit()}>
              {submitting ? t('wizard.review.submitting') : t('wizard.review.submit')}
            </Button>
          ) : (
            <Button type="button" disabled={busy || saveState === 'saving'} onClick={() => void next()}>
              {t('wizard.next')} <ChevronRight size={18} className="rtl:rotate-180" aria-hidden="true" />
            </Button>
          )}
        </div>
      </div>
      {blocker.state === 'blocked' && (
        <ModalOverlay role="alertdialog" aria-label={t('wizard.leave.title')} className="fixed inset-0 z-40 flex items-center justify-center bg-black/40 p-4">
          <div className="w-full max-w-sm rounded-lg bg-surface p-4">
            <h2 className="mb-1 font-semibold">{t('wizard.leave.title')}</h2>
            <p className="mb-4 text-sm">{t('wizard.leave.body')}</p>
            <div className="flex justify-end gap-2">
              <Button variant="secondary" onClick={() => blocker.reset()}>{t('wizard.leave.stay')}</Button>
              <Button variant="danger" onClick={() => blocker.proceed()}>{t('wizard.leave.leave')}</Button>
            </div>
          </div>
        </ModalOverlay>
      )}
    </div>
  );
}
