import { useEffect, useId, useRef } from 'react';
import type { ClipboardEvent, KeyboardEvent, ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import clsx from 'clsx';

export interface CodeInputProps {
  /** Digits typed so far (no gaps). */
  value: string;
  onChange: (value: string) => void;
  /** Number of boxes (4 or 6; 4–8 allowed). */
  length: number;
  /** Called once when the last box gets filled by the user (type, paste or auto-fill). Never while disabled. */
  onComplete?: (code: string) => void;
  /** Visible group label; also the accessible name of the group. */
  label: string;
  helper?: ReactNode;
  /** Id of an element that describes the current error (e.g. the alert above the form). */
  errorId?: string;
  invalid?: boolean;
  disabled?: boolean;
  autoFocus?: boolean;
}

const EASTERN = '٠١٢٣٤٥٦٧٨٩';
const PERSIAN = '۰۱۲۳۴۵۶۷۸۹';

/** Keeps the digits of a text, turning Arabic-Indic and Persian digits into Western ones. */
export function digitsOnly(text: string): string {
  let out = '';
  for (const ch of text) {
    if (ch >= '0' && ch <= '9') out += ch;
    else if (EASTERN.includes(ch)) out += String(EASTERN.indexOf(ch));
    else if (PERSIAN.includes(ch)) out += String(PERSIAN.indexOf(ch));
  }
  return out;
}

/**
 * One rounded box per digit (CR-6). Typing moves on, Backspace goes back, a paste fills all boxes.
 * The row is always LTR so the digits keep their order in Arabic pages. After the code is sent and
 * comes back empty (wrong code), focus returns to the first box.
 */
export function CodeInput({ value, onChange, length, onComplete, label, helper, errorId, invalid = false, disabled = false, autoFocus = false }: CodeInputProps) {
  const { t } = useTranslation();
  const id = useId();
  const refs = useRef<Array<HTMLInputElement | null>>([]);
  const pendingFocus = useRef(false);
  const prev = useRef(value);

  const focusBox = (i: number) => {
    const el = refs.current[Math.max(0, Math.min(i, length - 1))];
    el?.focus();
    el?.select();
  };

  useEffect(() => {
    if (autoFocus && !disabled) focusBox(0);
    // once, on mount
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  // The code was cleared (wrong code, or a new one was sent): back to the first box as soon as it can take focus.
  useEffect(() => {
    const cleared = value === '' && prev.current !== '';
    prev.current = value;
    if (!disabled && value === '' && (pendingFocus.current || cleared)) {
      pendingFocus.current = false;
      focusBox(0);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [value, disabled]);

  function emit(next: string) {
    const v = next.slice(0, length);
    if (v === value) return;
    onChange(v);
    if (v.length === length && !disabled) {
      pendingFocus.current = true;
      onComplete?.(v);
    }
  }

  function fillFrom(i: number, digits: string) {
    if (!digits) return;
    emit(value.slice(0, i) + digits);
    focusBox(Math.min(i + digits.length, length - 1));
  }

  function onBoxChange(i: number, raw: string) {
    const digits = digitsOnly(raw);
    if (digits === '') {
      // Non-digits are ignored; an emptied box removes its digit.
      if (raw === '' && value[i] !== undefined) {
        emit(value.slice(0, i) + value.slice(i + 1));
      }
      return;
    }
    // One box holds one digit: a longer text (auto-fill, a paste the browser did not hand us) spreads out.
    fillFrom(i, digits.length > 1 && value[i] !== undefined && digits.length === 2 ? digits.slice(-1) : digits);
  }

  function onKeyDown(i: number, e: KeyboardEvent<HTMLInputElement>) {
    if (e.key === 'Backspace') {
      e.preventDefault();
      if (value[i] !== undefined) emit(value.slice(0, i) + value.slice(i + 1));
      else if (i > 0) {
        emit(value.slice(0, i - 1) + value.slice(i));
        focusBox(i - 1);
      }
    } else if (e.key === 'ArrowLeft') {
      e.preventDefault();
      focusBox(i - 1);
    } else if (e.key === 'ArrowRight') {
      e.preventDefault();
      focusBox(i + 1);
    }
  }

  function onPaste(i: number, e: ClipboardEvent<HTMLInputElement>) {
    const digits = digitsOnly(e.clipboardData.getData('text'));
    e.preventDefault();
    if (!digits) return;
    fillFrom(digits.length >= length ? 0 : i, digits);
  }

  const labelId = `${id}-label`;
  const valueId = `${id}-value`;
  const helperId = `${id}-helper`;
  const describedBy = [errorId, helper ? helperId : null, valueId].filter(Boolean).join(' ');

  return (
    <div className="flex flex-col gap-1">
      <span id={labelId} className="text-sm font-medium text-fg">
        {label}
      </span>
      <div role="group" aria-labelledby={labelId} aria-describedby={describedBy} dir="ltr" className="flex justify-center gap-2" data-testid="code-input">
        {Array.from({ length }, (_, i) => (
          <input
            key={i}
            ref={(el) => {
              refs.current[i] = el;
            }}
            type="text"
            inputMode="numeric"
            pattern="[0-9]*"
            autoComplete={i === 0 ? 'one-time-code' : 'off'}
            aria-label={t('auth.codeDigit', { n: i + 1, total: length })}
            aria-invalid={invalid || undefined}
            aria-describedby={errorId}
            disabled={disabled}
            value={value[i] ?? ''}
            onChange={(e) => onBoxChange(i, e.target.value)}
            onKeyDown={(e) => onKeyDown(i, e)}
            onPaste={(e) => onPaste(i, e)}
            onMouseDown={(e) => {
              // A click lands on the next free box at most; its text is selected so a new digit replaces it.
              if (i > value.length) {
                e.preventDefault();
                focusBox(value.length);
              }
            }}
            onFocus={(e) => e.currentTarget.select()}
            className={clsx(
              'h-12 w-11 rounded-lg border bg-surface text-center text-lg font-semibold text-fg sm:w-12',
              'hover:border-fg-secondary focus:border-fg focus:outline-2 focus:outline-focus',
              'disabled:opacity-40 disabled:cursor-not-allowed',
              invalid ? 'border-error' : 'border-line-strong',
            )}
          />
        ))}
      </div>
      {/* The entered code, read as single digits by screen readers. */}
      <span id={valueId} className="sr-only">
        {value ? value.split('').join(' ') : ''}
      </span>
      {helper && (
        <p id={helperId} className="text-xs text-fg-tertiary">
          {helper}
        </p>
      )}
    </div>
  );
}
