import { useEffect, useRef } from 'react';
import type { HTMLAttributes, RefObject } from 'react';

const FOCUSABLE = 'a[href],button:not([disabled]),input:not([disabled]):not([type="hidden"]),select:not([disabled]),textarea:not([disabled]),[tabindex]:not([tabindex="-1"])';

/** Modal focus handling (WCAG 2.4.3): moves focus in on open, keeps Tab/Shift+Tab inside, gives focus back to the opener on close. */
export function useDialogFocus<T extends HTMLElement>(): RefObject<T | null> {
  const ref = useRef<T>(null);
  useEffect(() => {
    const opener = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    const node = ref.current;
    const items = () => (node ? Array.from(node.querySelectorAll<HTMLElement>(FOCUSABLE)).filter((el) => !el.closest('[hidden],[inert]')) : []);
    const first = items()[0];
    if (first) first.focus();
    else if (node) {
      node.tabIndex = -1;
      node.focus();
    }
    const onKey = (e: KeyboardEvent) => {
      if (e.key !== 'Tab' || !node) return;
      const list = items();
      if (list.length === 0) {
        e.preventDefault();
        return;
      }
      const a = list[0];
      const z = list[list.length - 1];
      const active = document.activeElement;
      if (!node.contains(active)) {
        e.preventDefault();
        a.focus();
      } else if (e.shiftKey && active === a) {
        e.preventDefault();
        z.focus();
      } else if (!e.shiftKey && active === z) {
        e.preventDefault();
        a.focus();
      }
    };
    document.addEventListener('keydown', onKey);
    return () => {
      document.removeEventListener('keydown', onKey);
      if (opener && opener.isConnected) opener.focus();
    };
  }, []);
  return ref;
}

/** A modal overlay (role set by the caller) with the focus handling above. Mount it only while open. */
export function ModalOverlay(props: HTMLAttributes<HTMLDivElement>) {
  const ref = useDialogFocus<HTMLDivElement>();
  return <div ref={ref} aria-modal="true" {...props} />;
}
