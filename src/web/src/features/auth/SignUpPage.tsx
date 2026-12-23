import { Link } from 'react-router';
import { useTranslation } from 'react-i18next';
import { Mail, Smartphone } from 'lucide-react';
import { Button } from '../../shared/ui';
import { AuthCard, AuthLink, Divider } from './components/parts';
import { ExternalSignIn } from './components/ExternalSignIn';

/** AU-02: method chooser for a new client account. */
export default function SignUpPage() {
  const { t } = useTranslation();
  return (
    <AuthCard title={t('auth.signUpTitle')} lead={t('auth.signUpLead')}>
      <Button asChild size="lg" icon={<Mail size={20} aria-hidden="true" />}>
        <Link to="/auth/sign-up/email">{t('auth.signUpWithEmail')}</Link>
      </Button>
      <Button asChild variant="secondary" size="lg" icon={<Smartphone size={20} aria-hidden="true" />}>
        <Link to="/auth/otp">{t('auth.signUpWithMobile')}</Link>
      </Button>
      <Divider label={t('auth.or')} />
      <ExternalSignIn mode="signUp" />
      <p className="text-sm">
        {t('auth.haveAccount')} <AuthLink to="/auth/sign-in">{t('auth.signInLink')}</AuthLink>
      </p>
    </AuthCard>
  );
}
