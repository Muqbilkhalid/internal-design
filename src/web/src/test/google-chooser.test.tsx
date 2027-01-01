import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AuthProvider, useAuth } from '../features/auth/AuthContext';
import { disableGoogleAutoSelect, renderGoogleButton } from '../features/auth/externalProviders';
import { empty, me, mockApi } from './helpers';
import type { SessionUser } from '../features/auth/roles';

function fakeGoogle() {
  const id = { initialize: vi.fn(), renderButton: vi.fn(), disableAutoSelect: vi.fn() };
  (window as unknown as { google: unknown }).google = { accounts: { id } };
  return id;
}

afterEach(() => {
  delete (window as unknown as { google?: unknown }).google;
  vi.unstubAllEnvs();
});

function SignOutButton() {
  const { signOut } = useAuth();
  return <button onClick={() => void signOut()}>out</button>;
}

describe('Google account chooser (CR-6)', () => {
  it('initializes Google with auto_select false', async () => {
    const id = fakeGoogle();
    // the script is "already loaded": the loader resolves when the element is added
    const spy = vi.spyOn(document.head, 'appendChild').mockImplementation((el) => {
      queueMicrotask(() => (el as HTMLScriptElement).onload?.(new Event('load')));
      return el;
    });
    await renderGoogleButton(document.createElement('div'), { text: 'signin_with', locale: 'en', onToken: () => {} });
    spy.mockRestore();
    expect(id.initialize).toHaveBeenCalledWith(expect.objectContaining({ auto_select: false }));
    expect(id.renderButton).toHaveBeenCalled();
  });

  it('sign-out calls disableAutoSelect', async () => {
    const id = fakeGoogle();
    mockApi({ 'POST /api/v1/auth/logout': () => empty() });
    render(
      <AuthProvider initialUser={{ ...me(['Client']), role: 'client' } as unknown as SessionUser}>
        <SignOutButton />
      </AuthProvider>,
    );
    await userEvent.setup().click(screen.getByRole('button', { name: 'out' }));
    await waitFor(() => expect(id.disableAutoSelect).toHaveBeenCalledTimes(1));
  });

  it('is safe when the Google library is not loaded or has no such function', () => {
    expect(() => disableGoogleAutoSelect()).not.toThrow();
    (window as unknown as { google: unknown }).google = { accounts: { id: {} } };
    expect(() => disableGoogleAutoSelect()).not.toThrow();
    const id = fakeGoogle();
    id.disableAutoSelect.mockImplementation(() => {
      throw new Error('boom');
    });
    expect(() => disableGoogleAutoSelect()).not.toThrow();
  });
});
