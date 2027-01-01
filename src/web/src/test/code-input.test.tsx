import { useState } from 'react';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { CodeInput, digitsOnly } from '../shared/ui/CodeInput';
import { setLanguage } from '../shared/lib/i18n';

/** Small host: optional "server" that rejects the code (clears it) like the screens do. */
function Host({ length, onComplete, rejectAfter = false, disabled = false }: { length: number; onComplete: (c: string) => void; rejectAfter?: boolean; disabled?: boolean }) {
  const [value, setValue] = useState('');
  const [busy, setBusy] = useState(false);
  return (
    <div dir="rtl">
      <CodeInput
        label="Code"
        length={length}
        value={value}
        onChange={setValue}
        disabled={disabled || busy}
        errorId="err"
        invalid={rejectAfter}
        onComplete={(c) => {
          onComplete(c);
          if (rejectAfter) {
            setBusy(true);
            setTimeout(() => {
              setValue('');
              setBusy(false);
            }, 0);
          }
        }}
      />
    </div>
  );
}

const boxes = () => within(screen.getByRole('group', { name: 'Code' })).getAllByRole('textbox') as HTMLInputElement[];
const shown = () => boxes().map((b) => b.value).join('');

beforeEach(async () => {
  await setLanguage('en');
});

describe('CodeInput', () => {
  it('renders one box per digit for 4 and 6, with one group label and the right input hints', () => {
    const { unmount } = render(<Host length={4} onComplete={() => {}} />);
    expect(boxes()).toHaveLength(4);
    expect(boxes()[0]).toHaveAttribute('autocomplete', 'one-time-code');
    for (const b of boxes()) expect(b).toHaveAttribute('inputmode', 'numeric');
    expect(boxes()[1]).toHaveAccessibleName('Digit 2 of 4');
    unmount();
    render(<Host length={6} onComplete={() => {}} />);
    expect(boxes()).toHaveLength(6);
  });

  it('keeps the digit order (dir=ltr) inside an Arabic page', () => {
    render(<Host length={4} onComplete={() => {}} />);
    expect(screen.getByRole('group', { name: 'Code' })).toHaveAttribute('dir', 'ltr');
  });

  it('typing moves to the next box, ignores non-digits and announces the code', async () => {
    const user = userEvent.setup();
    render(<Host length={4} onComplete={() => {}} />);
    await user.click(boxes()[0]!);
    await user.keyboard('1a2');
    expect(shown()).toBe('12');
    expect(boxes()[2]).toHaveFocus();
    expect(screen.getByRole('group', { name: 'Code' })).toHaveAccessibleDescription('1 2');
  });

  it('Backspace clears the box, and on an empty box goes back', async () => {
    const user = userEvent.setup();
    render(<Host length={4} onComplete={() => {}} />);
    await user.click(boxes()[0]!);
    await user.keyboard('123');
    await user.keyboard('{Backspace}');
    expect(shown()).toBe('12');
    expect(boxes()[2]).toHaveFocus();
    await user.keyboard('{Backspace}');
    expect(shown()).toBe('1');
    expect(boxes()[1]).toHaveFocus();
  });

  it('a paste fills all boxes, also with Arabic-Indic digits, and sends once', async () => {
    const user = userEvent.setup();
    const done = vi.fn();
    render(<Host length={6} onComplete={done} />);
    await user.click(boxes()[0]!);
    await user.paste('١٢٣٤٥٦');
    expect(shown()).toBe('123456');
    expect(done).toHaveBeenCalledTimes(1);
    expect(done).toHaveBeenCalledWith('123456');
  });

  it('auto-submits once when the last digit is typed, not before', async () => {
    const user = userEvent.setup();
    const done = vi.fn();
    render(<Host length={4} onComplete={done} />);
    await user.click(boxes()[0]!);
    await user.keyboard('123');
    expect(done).not.toHaveBeenCalled();
    await user.keyboard('4');
    expect(done).toHaveBeenCalledTimes(1);
    expect(done).toHaveBeenCalledWith('1234');
    // the same code is never announced again by re-rendering
    await user.tab();
    expect(done).toHaveBeenCalledTimes(1);
  });

  it('after a wrong code the boxes clear and focus returns to the first box', async () => {
    const user = userEvent.setup();
    const done = vi.fn();
    render(<Host length={4} onComplete={done} rejectAfter />);
    await user.click(boxes()[0]!);
    await user.keyboard('1111');
    await waitFor(() => expect(shown()).toBe(''));
    await waitFor(() => expect(boxes()[0]).toHaveFocus());
    await user.keyboard('2222');
    await waitFor(() => expect(done).toHaveBeenCalledTimes(2));
    expect(done).toHaveBeenLastCalledWith('2222');
  });

  it('a disabled input takes no digits and sends nothing', async () => {
    const user = userEvent.setup();
    const done = vi.fn();
    render(<Host length={4} onComplete={done} disabled />);
    await user.click(boxes()[0]!);
    await user.keyboard('1234');
    expect(shown()).toBe('');
    expect(done).not.toHaveBeenCalled();
  });

  it('digitsOnly converts Arabic-Indic and Persian digits', () => {
    expect(digitsOnly('١٢٣ ۴۵۶ x7')).toBe('1234567');
  });
});
