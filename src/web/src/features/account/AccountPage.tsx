import { useCallback, useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert, Button, Spinner } from '../../shared/ui';
import { errorMessage } from '../../shared/lib/errors';
import { useAuth } from '../auth/AuthContext';
import { loadLogins } from './accountService';
import type { LoginMethods } from './accountService';
import { DeleteSection, ExportSection } from './DataSections';
import { LoginsSection } from './LoginsSection';
import { LanguageSection, ProfileSection } from './ProfileSections';

/** /client/account, /freelancer/account, /admin/account. Deleting the account is offered to clients only. */
export default function AccountPage() {
  const { t } = useTranslation();
  const { user } = useAuth();
  const [methods, setMethods] = useState<LoginMethods | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(() => {
    setError(null);
    loadLogins().then(setMethods, (e: unknown) => setError(errorMessage(e, t)));
  }, [t]);

  useEffect(() => {
    // Initial load: state is set only when the answer arrives.
    loadLogins().then(setMethods, (e: unknown) => setError(errorMessage(e, t)));
  }, [t]);

  return (
    <div className="mx-auto flex max-w-2xl flex-col gap-4">
      <h1 className="text-2xl font-semibold">{t('account.title')}</h1>
      <ProfileSection mobile={methods?.mobile} />
      <LanguageSection />
      {error && (
        <Alert variant="error">
          <p>{error}</p>
          <Button variant="tertiary" size="sm" onClick={load}>
            {t('states.retry')}
          </Button>
        </Alert>
      )}
      {!methods && !error && (
        <div className="flex justify-center p-4" role="status" aria-label={t('states.loading')}>
          <Spinner size={28} />
        </div>
      )}
      {methods && <LoginsSection methods={methods} onChange={setMethods} />}
      <ExportSection />
      {methods && user?.role === 'client' && <DeleteSection methods={methods} />}
    </div>
  );
}
