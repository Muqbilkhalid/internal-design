import { createContext, useCallback, useContext, useMemo, useState } from 'react';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert } from './Alert';
import type { AlertVariant } from './Alert';

interface ToastItem {
  id: number;
  variant: AlertVariant;
  text: string;
}
interface ToastApi {
  show: (text: string, variant?: AlertVariant) => void;
}
const ToastContext = createContext<ToastApi>({ show: () => undefined });

/** Toasts for outcomes that are not tied to a field (success, 403/409 answers). They stay until dismissed or 6 s pass. */
export function ToastProvider({ children }: { children: ReactNode }) {
  const { t } = useTranslation();
  const [items, setItems] = useState<ToastItem[]>([]);
  const dismiss = useCallback((id: number) => setItems((list) => list.filter((i) => i.id !== id)), []);
  const show = useCallback(
    (text: string, variant: AlertVariant = 'info') => {
      const id = Date.now() + Math.random();
      setItems((list) => [...list, { id, variant, text }]);
      setTimeout(() => dismiss(id), 6000);
    },
    [dismiss],
  );
  const api = useMemo(() => ({ show }), [show]);
  return (
    <ToastContext.Provider value={api}>
      {children}
      <div className="fixed bottom-4 end-4 z-50 flex w-80 max-w-[90vw] flex-col gap-2">
        {items.map((i) => (
          <div key={i.id} className="shadow-lg">
            <Alert variant={i.variant}>
              <div className="flex items-start justify-between gap-2">
                <span>{i.text}</span>
                <button type="button" className="text-xs underline" onClick={() => dismiss(i.id)}>
                  {t('toast.dismiss')}
                </button>
              </div>
            </Alert>
          </div>
        ))}
      </div>
    </ToastContext.Provider>
  );
}

export const useToast = (): ToastApi => useContext(ToastContext);
