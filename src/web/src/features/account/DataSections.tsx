import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Download } from 'lucide-react';
import { Alert, Button, Card } from '../../shared/ui';
import { errorMessage } from '../../shared/lib/errors';
import { useAuth } from '../auth/AuthContext';
import { deleteAccount, downloadJson, exportData } from './accountService';
import type { LoginMethods } from './accountService';
import { ReauthDialog } from './ReauthDialog';

/** PDPL: the user downloads all personal data we hold, as a JSON file. */
export function ExportSection() {
  const { t } = useTranslation();
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);

  async function onExport() {
    setMessage(null);
    setBusy(true);
    try {
      const data = await exportData();
      downloadJson(data, `my-data-${data.generatedAt.slice(0, 10)}.json`);
      setMessage({ ok: true, text: t('account.export.done') });
    } catch (e) {
      setMessage({ ok: false, text: errorMessage(e, t) });
    } finally {
      setBusy(false);
    }
  }

  return (
    <Card>
      <h2 className="mb-1 text-lg font-semibold">{t('account.export.title')}</h2>
      <p className="mb-4 text-sm text-fg-secondary">{t('account.export.help')}</p>
      {message && (
        <div className="mb-3">
          <Alert variant={message.ok ? 'success' : 'error'}>{message.text}</Alert>
        </div>
      )}
      <Button variant="secondary" icon={<Download size={20} aria-hidden="true" />} loading={busy} onClick={() => void onExport()}>
        {t('account.export.button')}
      </Button>
    </Card>
  );
}

/** Clients only (freelancers and admins are deactivated by an admin). Re-authentication, confirm, then sign out. */
export function DeleteSection({ methods }: { methods: LoginMethods }) {
  const { t } = useTranslation();
  const { signOut } = useAuth();
  const [open, setOpen] = useState(false);

  return (
    <Card className="border-error">
      <h2 className="mb-1 text-lg font-semibold text-danger">{t('account.delete.title')}</h2>
      <p className="mb-4 text-sm text-fg-secondary">{t('account.delete.help')}</p>
      <Button variant="danger-outline" onClick={() => setOpen(true)}>
        {t('account.delete.button')}
      </Button>
      {open && (
        <ReauthDialog
          methods={methods}
          title={t('account.delete.confirmTitle')}
          description={t('account.delete.confirmText')}
          confirmLabel={t('account.delete.confirm')}
          danger
          onClose={() => setOpen(false)}
          onConfirm={async (token) => {
            await deleteAccount(token);
            await signOut();
          }}
        />
      )}
    </Card>
  );
}
