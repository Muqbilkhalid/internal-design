import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Field, Input } from '../../shared/ui';
import { errorMessage } from '../../shared/lib/errors';
import { forgotPassword } from './authService';
import { AuthCard, AuthLink } from './components/parts';
import { emailRule } from './validation';
import { useSchema } from './useSchema';

const makeSchema = (t: Parameters<typeof emailRule>[0]) => z.object({ email: emailRule(t) });

/** AU-09: request a reset link. The answer is the same whether or not the email has an account. */
export default function ForgotPasswordPage() {
  const { t } = useTranslation();
  const [sent, setSent] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  const schema = useSchema(makeSchema);
  const {
    register,
    handleSubmit,
    formState: { errors, isSubmitting },
  } = useForm<{ email: string }>({ resolver: zodResolver(schema), defaultValues: { email: '' } });

  const onSubmit = handleSubmit(async ({ email }) => {
    setFormError(null);
    try {
      await forgotPassword(email.trim());
      setSent(true);
    } catch (e) {
      setFormError(errorMessage(e, t));
    }
  });

  return (
    <AuthCard title={t('auth.forgotTitle')} lead={sent ? undefined : t('auth.forgotLead')}>
      {sent ? (
        <Alert variant="success">{t('auth.forgotSent')}</Alert>
      ) : (
        <form onSubmit={onSubmit} noValidate className="flex flex-col gap-4">
          {formError && <Alert variant="error">{formError}</Alert>}
          <Field label={t('auth.email')} error={errors.email?.message}>
            <Input type="email" autoComplete="email" ltr disabled={isSubmitting} {...register('email')} />
          </Field>
          <Button type="submit" size="lg" loading={isSubmitting}>
            {t('auth.sendLink')}
          </Button>
        </form>
      )}
      <AuthLink to="/auth/sign-in">{t('auth.backToSignIn')}</AuthLink>
    </AuthCard>
  );
}
