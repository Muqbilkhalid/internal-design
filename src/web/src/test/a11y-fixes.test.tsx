import { useState } from 'react';
import { describe, expect, it } from 'vitest';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ModalOverlay } from '../shared/ui';

function Host() {
  const [open, setOpen] = useState(false);
  return (
    <div>
      <button onClick={() => setOpen(true)}>open</button>
      {open && (
        <ModalOverlay role="alertdialog" aria-label="confirm">
          <button onClick={() => setOpen(false)}>first</button>
          <button>last</button>
        </ModalOverlay>
      )}
    </div>
  );
}

describe('modal focus (A11Y-03)', () => {
  it('moves focus in, traps Tab and Shift+Tab, and returns focus to the opener', async () => {
    const user = userEvent.setup();
    render(<Host />);
    const opener = screen.getByRole('button', { name: 'open' });
    await user.click(opener);
    expect(document.activeElement).toBe(screen.getByRole('button', { name: 'first' }));
    await user.tab();
    expect(document.activeElement).toBe(screen.getByRole('button', { name: 'last' }));
    await user.tab();
    expect(document.activeElement).toBe(screen.getByRole('button', { name: 'first' }));
    await user.tab({ shift: true });
    expect(document.activeElement).toBe(screen.getByRole('button', { name: 'last' }));
    await user.click(screen.getByRole('button', { name: 'first' }));
    expect(document.activeElement).toBe(opener);
  });
});
