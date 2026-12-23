import { render, screen, act } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { describe, expect, it } from 'vitest';
import i18n, { formatNumber, setLanguage, LANGUAGE_KEY } from '../shared/lib/i18n';
import { Button } from '../shared/ui';
import { LanguageSwitch } from '../shared/ui/LanguageSwitch';
import { AuthProvider } from '../features/auth/AuthContext';
import type { SessionUser } from '../features/auth/roles';
import { routes } from '../app/routes';

function renderAt(path: string, user: SessionUser | null) {
  const router = createMemoryRouter(routes, { initialEntries: [path] });
  render(
    <AuthProvider initialUser={user}>
      <RouterProvider router={router} />
    </AuthProvider>,
  );
  return router;
}

describe('i18n', () => {
  it('switches dir/lang on <html>, persists the choice and keeps Western digits', async () => {
    await act(() => setLanguage('ar'));
    expect(document.documentElement).toHaveAttribute('dir', 'rtl');
    expect(document.documentElement).toHaveAttribute('lang', 'ar');
    expect(formatNumber(1234)).toBe('1,234');

    render(<LanguageSwitch />);
    await userEvent.click(screen.getByRole('button'));
    expect(document.documentElement).toHaveAttribute('dir', 'ltr');
    expect(document.documentElement).toHaveAttribute('lang', 'en');
    expect(localStorage.getItem(LANGUAGE_KEY)).toBe('en');
    expect(i18n.language).toBe('en');
    await act(() => setLanguage('ar'));
  });
});

describe('Button', () => {
  it('is busy and not clickable while loading', () => {
    render(<Button loading>Save</Button>);
    const btn = screen.getByRole('button');
    expect(btn).toBeDisabled();
    expect(btn).toHaveAttribute('aria-busy', 'true');
  });
});

describe('role guard', () => {
  it('sends a signed-out visitor to sign-in', async () => {
    const router = renderAt('/admin', null);
    expect(await screen.findByRole('heading', { name: i18n.t('auth.signInTitle') })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe('/auth/sign-in');
  });

  it('sends a user with the wrong role to their own home', async () => {
    const router = renderAt('/admin', { role: 'client' });
    expect(await screen.findByRole('heading', { name: i18n.t('home.client') })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe('/client');
  });

  it('lets the right role in', async () => {
    renderAt('/admin', { role: 'admin' });
    expect(await screen.findByRole('heading', { name: i18n.t('home.admin') })).toBeInTheDocument();
  });
});
