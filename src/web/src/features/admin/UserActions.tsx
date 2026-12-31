import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert, Button } from '../../shared/ui';
import { errorMessage } from '../../shared/lib/errors';
import { useOptionalAuth } from '../auth/AuthContext';
import { useToast } from '../../shared/ui/Toast';
import { resendInvitation, setActive, unlockUser } from './adminService';
import type { UserKind } from './adminService';
import { ConfirmDialog } from './ui';

interface Props {
  kind: UserKind;
  user: { id: string; fullName: string; status: string; isLocked?: boolean };
  /** Called after a change so the list or page reloads. */
  onChanged: () => void;
}

/** Deactivate / reactivate (and resend invitation for INVITED freelancers and admins). */
export function UserActions({ kind, user, onChanged }: Props) {
  const { t } = useTranslation();
  const auth = useOptionalAuth();
  const toast = useToast();
  const [confirm, setConfirm] = useState(false);
  const [unlock, setUnlock] = useState(false);
  const [busy, setBusy] = useState(false);
  const [note, setNote] = useState<{ ok: boolean; text: string } | null>(null);
  const status = user.status.toUpperCase();
  // The API refuses it (409 cannot_deactivate_self), so the admin's own row has no deactivate/reactivate action.
  const self = auth?.user?.id !== undefined && auth.user.id === user.id;
  const label = t(`admin.kind.${kind}`);

  async function run(job: () => Promise<void>, okText: string) {
    setBusy(true);
    setNote(null);
    try {
      await job();
      setNote({ ok: true, text: okText });
      onChanged();
    } catch (e) {
      setNote({ ok: false, text: errorMessage(e, t) });
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="flex flex-col items-start gap-1">
      <div className="flex flex-wrap gap-1">
        {self ? null : status === 'DEACTIVATED' ? (
          <Button size="sm" variant="secondary" disabled={busy} onClick={() => void run(async () => void (await setActive(kind, user.id, true)), t('admin.reactivated'))}>
            {t('admin.reactivate')}
          </Button>
        ) : (
          <Button size="sm" variant="danger-outline" disabled={busy} onClick={() => setConfirm(true)}>
            {t('admin.deactivate')}
          </Button>
        )}
        {user.isLocked && (
          <Button size="sm" variant="secondary" disabled={busy} onClick={() => setUnlock(true)}>
            {t('userLock.unlock')}
          </Button>
        )}
        {status === 'INVITED' && kind !== 'clients' && (
          <Button
            size="sm"
            variant="secondary"
            disabled={busy}
            onClick={() => void run(() => resendInvitation(kind, user.id), t('admin.invitationSent'))}
          >
            {t('admin.resendInvitation')}
          </Button>
        )}
      </div>
      {note && (
        <div className="max-w-xs">
          <Alert variant={note.ok ? 'success' : 'error'}>{note.text}</Alert>
        </div>
      )}
      {unlock && (
        <ConfirmDialog
          title={t('userLock.unlockTitle', { name: user.fullName })}
          description={t('userLock.unlockText')}
          confirmLabel={t('userLock.unlock')}
          onClose={() => setUnlock(false)}
          onConfirm={async () => {
            await unlockUser(user.id);
            toast.show(t('userLock.unlocked'), 'success');
            onChanged();
          }}
        />
      )}
      {confirm && (
        <ConfirmDialog
          title={t('admin.deactivateTitle', { name: user.fullName })}
          description={t('admin.deactivateText', { kind: label })}
          confirmLabel={t('admin.deactivate')}
          danger
          withReason={kind === 'freelancers'}
          onClose={() => setConfirm(false)}
          onConfirm={async (reason) => {
            await setActive(kind, user.id, false, reason);
            setNote({ ok: true, text: t('admin.deactivated') });
            onChanged();
          }}
        />
      )}
    </div>
  );
}
