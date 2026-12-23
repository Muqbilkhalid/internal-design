import { useEffect, useRef, useState } from 'react';
import type { FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import clsx from 'clsx';
import { EyeOff, Paperclip, Send, X } from 'lucide-react';
import { Alert, Button, Card, Spinner } from '../../shared/ui';
import { describeProblem } from '../../shared/lib/apiProblem';
import { formatDate, Modal } from '../admin/ui';
import { Field } from '../../shared/ui';
import { TextArea } from '../projects/detail/TextArea';
import { MAX_UPLOAD_MB, checkFile, uploadFile } from '../projects/api/filesApi';
import type { FileInfo } from '../projects/api/filesApi';
import { getFileLink } from '../freelancer/api';
import type { Role } from '../auth/roles';
import type { ChatAttachment, ChatMessage } from './chatApi';
import { BODY_MAX, HIDE_REASON_MAX, MAX_ATTACHMENTS, composeProblem, formatSize, hideReasonProblem } from './chatRules';
import { useChat } from './useChat';

interface Props {
  projectId: string;
  role: Role;
  myId?: string;
}

const roleKey = (r: string) => (r === 'ADMIN' ? 'admin' : r === 'FREELANCER' ? 'freelancer' : 'client');

function AttachmentLink({ a }: { a: ChatAttachment }) {
  const { t } = useTranslation();
  const [failed, setFailed] = useState(false);
  const open = async () => {
    try {
      setFailed(false);
      window.open((await getFileLink(a.fileId)).url, '_blank', 'noopener');
    } catch {
      setFailed(true);
    }
  };
  return (
    <span className="flex flex-col">
      <button type="button" onClick={() => void open()} className="flex items-center gap-1 text-start text-sm underline">
        <Paperclip size={14} aria-hidden="true" />
        <span className="break-all">{a.name}</span>
        <span className="text-xs text-fg-tertiary" dir="ltr">({formatSize(a.sizeBytes)})</span>
      </button>
      {failed && <span role="alert" className="text-xs text-error">{t('chat.downloadFailed')}</span>}
    </span>
  );
}

function MessageItem({ m, mine, lng, canHide, onHide }: { m: ChatMessage; mine: boolean; lng: string; canHide: boolean; onHide: (m: ChatMessage) => void }) {
  const { t } = useTranslation();
  const who = m.senderName ?? t(`chat.role.${roleKey(m.senderRole)}`);
  return (
    <li className={clsx('flex', mine ? 'justify-end' : 'justify-start')} data-testid="chat-message">
      <div className={clsx('max-w-[85%] rounded-lg border p-3 text-sm', mine ? 'border-primary/30 bg-tone-info-bg' : 'border-line bg-surface')}>
        <p className="mb-1 flex flex-wrap items-center gap-x-2 text-xs text-fg-secondary">
          <span className="font-medium text-fg">{mine ? t('chat.you') : who}</span>
          {!mine && m.senderName && <span>· {t(`chat.role.${roleKey(m.senderRole)}`)}</span>}
          <time dateTime={m.createdAt}>{formatDate(m.createdAt, lng, true)}</time>
        </p>
        {m.isHidden ? (
          <p className="flex items-center gap-1 italic text-fg-tertiary">
            <EyeOff size={14} aria-hidden="true" /> {t('chat.hiddenPlaceholder')}
          </p>
        ) : null}
        {/* Admins still get the text of a hidden message (with the reason); other roles get none. */}
        {m.body && (!m.isHidden || m.hiddenReason !== null) && (
          <p className={clsx('whitespace-pre-wrap break-words', m.isHidden && 'mt-1 text-fg-secondary')}>{m.body}</p>
        )}
        {m.attachments.length > 0 && (
          <div className="mt-2 flex flex-col gap-1">{m.attachments.map((a) => <AttachmentLink key={a.fileId} a={a} />)}</div>
        )}
        {m.isHidden && m.hiddenReason && (
          <p className="mt-1 text-xs text-fg-tertiary">{t('chat.hiddenReason', { reason: m.hiddenReason })}</p>
        )}
        {canHide && !m.isHidden && (
          <button type="button" onClick={() => onHide(m)} className="mt-1 flex items-center gap-1 text-xs text-danger underline">
            <EyeOff size={12} aria-hidden="true" /> {t('chat.hide')}
          </button>
        )}
      </div>
    </li>
  );
}

function HideDialog({ message, onClose, onConfirm }: { message: ChatMessage; onClose: () => void; onConfirm: (id: string, reason: string) => Promise<void> }) {
  const { t } = useTranslation();
  const [reason, setReason] = useState('');
  const [problem, setProblem] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const submit = async (e: FormEvent) => {
    e.preventDefault();
    const bad = hideReasonProblem(reason);
    if (bad) return setProblem(t(`chat.hideReason.${bad}`, { min: 5, max: HIDE_REASON_MAX }));
    setBusy(true);
    try {
      await onConfirm(message.id, reason);
      onClose();
    } catch (err) {
      setProblem(describeProblem(err, t).message);
      setBusy(false);
    }
  };
  return (
    <Modal title={t('chat.hideTitle')} onClose={onClose}>
      <form onSubmit={(e) => void submit(e)} className="flex flex-col gap-3" noValidate>
        <p className="text-sm text-fg-secondary">{t('chat.hideHelp')}</p>
        <Field label={t('chat.hideReasonLabel')} error={problem ?? undefined}>
          <TextArea value={reason} maxLength={HIDE_REASON_MAX} onChange={(e) => setReason(e.target.value)} />
        </Field>
        <div className="flex justify-end gap-2">
          <Button type="button" variant="secondary" onClick={onClose}>{t('chat.cancel')}</Button>
          <Button type="submit" variant="danger" loading={busy} disabled={busy}>{t('chat.hideConfirm')}</Button>
        </div>
      </form>
    </Modal>
  );
}

function Composer({ onSend }: { onSend: (text: string, fileIds: string[]) => Promise<void> }) {
  const { t } = useTranslation();
  const input = useRef<HTMLInputElement>(null);
  const [text, setText] = useState('');
  const [files, setFiles] = useState<FileInfo[]>([]);
  const [uploading, setUploading] = useState(0);
  const [sending, setSending] = useState(false);
  const [problems, setProblems] = useState<string[]>([]);

  const pick = async (list: FileList | null) => {
    if (!list) return;
    const fails: string[] = [];
    let count = files.length;
    for (const file of Array.from(list)) {
      if (count >= MAX_ATTACHMENTS) {
        fails.push(t('chat.tooMany', { max: MAX_ATTACHMENTS }));
        break;
      }
      const bad = checkFile(file);
      if (bad) {
        fails.push(t(`wizard.references.${bad}`, { name: file.name, mb: MAX_UPLOAD_MB }));
        continue;
      }
      setUploading((n) => n + 1);
      try {
        const info = await uploadFile(file, 'CHAT_ATTACHMENT');
        setFiles((f) => [...f, info]);
        count += 1;
      } catch (e) {
        fails.push(t('wizard.references.failed', { name: file.name, message: describeProblem(e, t).message }));
      } finally {
        setUploading((n) => n - 1);
      }
    }
    setProblems(fails);
    if (input.current) input.current.value = '';
  };

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    const bad = composeProblem(text, files.length);
    if (bad) return setProblems([t(`chat.compose.${bad}`, { max: BODY_MAX })]);
    setSending(true);
    setProblems([]);
    try {
      await onSend(text, files.map((f) => f.id));
      setText('');
      setFiles([]);
    } catch (err) {
      setProblems([describeProblem(err, t).message]);
    } finally {
      setSending(false);
    }
  };

  const busy = sending || uploading > 0;
  return (
    <form onSubmit={(e) => void submit(e)} className="flex flex-col gap-2 border-t border-line pt-3" aria-label={t('chat.composer')}>
      {files.length > 0 && (
        <ul className="flex flex-wrap gap-2" aria-label={t('chat.attached')}>
          {files.map((f) => (
            <li key={f.id} className="flex items-center gap-1 rounded-md border border-line bg-subtle px-2 py-1 text-xs">
              <Paperclip size={12} aria-hidden="true" />
              <span className="break-all">{f.name}</span>
              <button type="button" aria-label={t('chat.removeFile', { name: f.name })} onClick={() => setFiles((l) => l.filter((x) => x.id !== f.id))}>
                <X size={12} aria-hidden="true" />
              </button>
            </li>
          ))}
        </ul>
      )}
      <textarea
        className="min-h-16 w-full rounded-md border border-line-strong bg-surface p-2"
        aria-label={t('chat.messageLabel')}
        placeholder={t('chat.placeholder')}
        value={text}
        maxLength={BODY_MAX}
        onChange={(e) => setText(e.target.value)}
      />
      {uploading > 0 && (
        <p role="status" className="flex items-center gap-2 text-sm text-fg-secondary"><Spinner size={16} /> {t('wizard.references.uploading')}</p>
      )}
      {problems.length > 0 && (
        <ul role="alert" className="flex flex-col gap-1 text-sm text-error">{problems.map((p, i) => <li key={i}>{p}</li>)}</ul>
      )}
      <div className="flex items-center justify-between gap-2">
        <Button type="button" variant="secondary" icon={<Paperclip size={16} aria-hidden="true" />} disabled={busy || files.length >= MAX_ATTACHMENTS} onClick={() => input.current?.click()}>
          {t('chat.attach')}
        </Button>
        <input ref={input} type="file" multiple hidden data-testid="chat-file-input" aria-label={t('chat.attach')} onChange={(e) => void pick(e.target.files)} />
        <span className="text-xs text-fg-tertiary">{t('chat.attachHint', { max: MAX_ATTACHMENTS })}</span>
        <Button type="submit" loading={sending} disabled={busy} icon={<Send size={16} aria-hidden="true" className="rtl:-scale-x-100" />}>
          {t('chat.send')}
        </Button>
      </div>
    </form>
  );
}

/** The project chat for any role: paged list, live messages, composer with attachments, admin hide, read-only and no-access states. */
export function ChatPanel({ projectId, role, myId }: Props) {
  const { t, i18n } = useTranslation();
  const chat = useChat(projectId, myId);
  const [hiding, setHiding] = useState<ChatMessage | null>(null);
  const end = useRef<HTMLDivElement>(null);
  const count = chat.messages.length;
  const lastId = chat.messages[count - 1]?.id;
  const olderRef = useRef(false);

  useEffect(() => {
    // Keep the newest message in view, but not when older ones were just added at the top.
    if (olderRef.current) olderRef.current = false;
    else end.current?.scrollIntoView?.({ block: 'end' });
  }, [lastId]);

  if (chat.status === 'loading') return <p role="status" className="flex items-center gap-2 text-fg-secondary"><Spinner size={18} /> {t('chat.loading')}</p>;
  if (chat.status === 'noAccess') return <Alert variant="warning">{t('chat.noAccess')}</Alert>;
  if (chat.status === 'error') {
    return (
      <Alert variant="error">
        {describeProblem(chat.error, t).message}{' '}
        <button type="button" className="underline" onClick={chat.reload}>{t('chat.retry')}</button>
      </Alert>
    );
  }

  return (
    <Card className="flex flex-col gap-3 p-4">
      {chat.hasOlder && (
        <Button type="button" variant="tertiary" size="sm" loading={chat.loadingOlder} onClick={() => { olderRef.current = true; void chat.loadOlder(); }}>
          {t('chat.loadOlder')}
        </Button>
      )}
      {count === 0 ? (
        <p className="py-8 text-center text-sm text-fg-secondary">{t('chat.empty')}</p>
      ) : (
        <ul className="flex max-h-[28rem] flex-col gap-2 overflow-y-auto" aria-label={t('chat.messages')} aria-live="polite">
          {chat.messages.map((m) => (
            <MessageItem key={m.id} m={m} mine={myId !== undefined && m.senderId === myId} lng={i18n.language} canHide={role === 'admin'} onHide={setHiding} />
          ))}
          <div ref={end} />
        </ul>
      )}
      {chat.canWrite ? (
        <Composer onSend={chat.send} />
      ) : (
        <Alert variant="info">{t('chat.readOnly')}</Alert>
      )}
      {hiding && <HideDialog message={hiding} onClose={() => setHiding(null)} onConfirm={chat.hide} />}
    </Card>
  );
}
