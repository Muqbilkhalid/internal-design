import { useEffect, useRef, useState } from 'react';
import type { ReactNode } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { Link, useLocation, useNavigate, useSearchParams } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Field, Input, Spinner } from '../../shared/ui';
import { authError, isAttemptsExceeded } from './AccountLocked';
import { useAuth } from './AuthContext';
import { changeSignUpEmail, resendVerification, verifyEmail } from './authService';
import { AuthCard, AuthLink, PasswordInput } from './components/parts';
import { roleHome, targetFor } from './roles';
import { codeRule, emailRule } from './validation';
import { useSchema } from './useSchema';
import { useCooldown } from './useCooldown';

const makeSchema = (t: Parameters<typeof codeRule>[0]) => z.object({ email: emailRule(t), code: codeRule(t) });

/**
 * AU-07: verify the email with the 6-digit code, or from the link in the email (`?token=`).
 * After an email sign-up (or a sign-in refused with 403 `email_not_verified`) nobody is signed in yet:
 * the right code signs the user in. The sign-up email can be corrected here (needs the password).
 */
export default function VerifyEmailPage() {
  const { t } = useTranslation();
  const { user, completeSignIn } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const [params] = useSearchParams();
  const token = params.get('token');
  const navState = location.state as { email?: string; notVerified?: boolean } | null;
  const [knownEmail, setKnownEmail] = useState(navState?.email ?? user?.email ?? '');
  const [changing, setChanging] = useState(false);
  const [changed, setChanged] = useState<string | null>(null);
  const [state, setState] = useState<'verifying' | 'form' | 'done'>(token ? 'verifying' : 'form');
  const [formError, setFormError] = useState<ReactNode>(null);
  const [resent, setResent] = useState(false);
  const { left, restart } = useCooldown(0);
  const schema = useSchema(makeSchema);
  const {
    register,
    handleSubmit,
    getValues,
    setValue,
    trigger,
    formState: { errors, isSubmitting },
  } = useForm<{ email: string; code: string }>({ resolver: zodResolver(schema), defaultValues: { email: knownEmail, code: '' } });

  const started = useRef(false);
  useEffect(() => {
    if (!token || started.current) return;
    started.current = true;
    verifyEmail({ token })
      .then(() => setState('done'))
      .catch((e: unknown) => {
        setFormError(authError(e, t));
        setState('form');
      });
    // Runs once for the link; later language changes must not repeat the call.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [token]);

  const onSubmit = handleSubmit(async ({ email, code }) => {
    setFormError(null);
    try {
      // Not signed in: the API answers with the tokens (client/freelancer) and the user lands on their home.
      const tokens = await verifyEmail({ email: email.trim(), code: code.trim(), signIn: !user });
      if (tokens) {
        const me = await completeSignIn(tokens);
        await navigate(targetFor(me.role, undefined), { replace: true });
        return;
      }
      setState('done');
    } catch (e) {
      setFormError(authError(e, t));
      if (isAttemptsExceeded(e)) {
        // The code is used up: clear it and let "send a new code" work at once.
        setValue('code', '');
        restart(0);
      }
    }
  });

  async function resend() {
    setFormError(null);
    setResent(false);
    setChanged(null);
    if (!(await trigger('email'))) return;
    try {
      await resendVerification(getValues('email').trim());
      setResent(true);
      restart(60);
    } catch (e) {
      setFormError(authError(e, t));
    }
  }

  async function onChangeEmail(newEmail: string, password: string) {
    setFormError(null);
    try {
      await changeSignUpEmail({ email: getValues('email').trim(), password, newEmail: newEmail.trim() });
      setKnownEmail(newEmail.trim());
      setValue('email', newEmail.trim());
      setChanged(newEmail.trim());
      setResent(false);
      setChanging(false);
      restart(60);
    } catch (e) {
      setFormError(authError(e, t));
    }
  }

  if (state === 'verifying') {
    return (
      <AuthCard title={t('auth.verifyEmailTitle')}>
        <div className="flex items-center gap-2" role="status">
          <Spinner size={20} /> {t('auth.verifying')}
        </div>
      </AuthCard>
    );
  }

  if (state === 'done') {
    return (
      <AuthCard title={t('auth.verifiedTitle')}>
        <Alert variant="success">{t('auth.verifiedBody')}</Alert>
        <Button asChild size="lg">
          <Link to={user ? roleHome[user.role] : '/auth/sign-in'}>{user ? t('auth.continue') : t('auth.signInLink')}</Link>
        </Button>
      </AuthCard>
    );
  }

  if (changing) {
    return (
      <ChangeEmailForm
        error={formError}
        onSubmit={onChangeEmail}
        onCancel={() => {
          setChanging(false);
          setFormError(null);
        }}
      />
    );
  }

  return (
    <AuthCard title={t('auth.verifyEmailTitle')} lead={knownEmail ? t('auth.verifyEmailLead', { email: knownEmail }) : t('auth.verifyEmailLeadNoEmail')}>
      <form onSubmit={onSubmit} noValidate className="flex flex-col gap-4">
        {formError && <Alert variant="error">{formError}</Alert>}
        {!user && navState?.notVerified && <Alert variant="info">{t('auth.verifyRequiredNote')}</Alert>}
        {resent && <Alert variant="success">{t('auth.codeResent')}</Alert>}
        {changed && <Alert variant="success">{t('auth.emailChanged', { email: changed })}</Alert>}
        <Field label={t('auth.email')} error={errors.email?.message}>
          <Input type="email" ltr readOnly={Boolean(knownEmail)} disabled={isSubmitting} {...register('email')} />
        </Field>
        <Field label={t('auth.code')} error={errors.code?.message}>
          <Input inputMode="numeric" autoComplete="one-time-code" maxLength={6} ltr disabled={isSubmitting} {...register('code')} />
        </Field>
        <Button type="submit" size="lg" loading={isSubmitting}>
          {t('auth.verify')}
        </Button>
      </form>
      <Button variant="tertiary" disabled={left > 0} onClick={() => void resend()}>
        {left > 0 ? t('auth.resendIn', { seconds: left }) : t('auth.resend')}
      </Button>
      {!user && knownEmail && (
        <Button variant="tertiary" onClick={() => setChanging(true)}>
          {t('auth.changeEmail')}
        </Button>
      )}
      {user && <AuthLink to={roleHome[user.role]}>{t('auth.verifyLater')}</AuthLink>}
    </AuthCard>
  );
}

/** Sign-up email correction: the password proves ownership; a new code goes to the new address. */
function ChangeEmailForm({
  error,
  onSubmit,
  onCancel,
}: {
  error: ReactNode;
  onSubmit: (newEmail: string, password: string) => Promise<void>;
  onCancel: () => void;
}) {
  const { t } = useTranslation();
  const schema = useSchema((tt) => z.object({ newEmail: emailRule(tt), password: z.string().min(1, tt('auth.validation.passwordRequired')) }));
  const {
    register,
    handleSubmit,
    formState: { errors, isSubmitting },
  } = useForm<{ newEmail: string; password: string }>({ resolver: zodResolver(schema), defaultValues: { newEmail: '', password: '' } });
  return (
    <AuthCard title={t('auth.changeEmailTitle')}>
      <form onSubmit={handleSubmit(({ newEmail, password }) => onSubmit(newEmail, password))} noValidate className="flex flex-col gap-4">
        {error && <Alert variant="error">{error}</Alert>}
        <Field label={t('auth.newEmail')} error={errors.newEmail?.message}>
          <Input type="email" autoComplete="email" ltr disabled={isSubmitting} {...register('newEmail')} />
        </Field>
        <Field label={t('auth.currentPassword')} error={errors.password?.message}>
          <PasswordInput autoComplete="current-password" disabled={isSubmitting} {...register('password')} />
        </Field>
        <Button type="submit" size="lg" loading={isSubmitting}>
          {t('auth.changeEmailSubmit')}
        </Button>
      </form>
      <Button variant="tertiary" onClick={onCancel}>
        {t('auth.changeEmailCancel')}
      </Button>
    </AuthCard>
  );
}
