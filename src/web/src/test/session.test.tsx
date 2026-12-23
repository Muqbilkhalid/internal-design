import { screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { api, refreshSession, setSessionLostHandler } from '../api/client';
import { tokenStore } from '../api/tokens';
import { clearUnsavedPick, pickLanguage, setLanguage, unsavedPick } from '../shared/lib/i18n';
import { empty, json, me, mockApi, problem, renderApp, tokens } from './helpers';

beforeEach(async () => {
  await setLanguage('en');
});
afterEach(() => {
  vi.unstubAllGlobals();
  tokenStore.clear();
  setSessionLostHandler(null);
  clearUnsavedPick();
});

describe('refresh by cookie', () => {
  it('refreshSession sends an empty body with credentials: include and keeps the access token only', async () => {
    const calls = mockApi({ 'POST /api/v1/auth/refresh': () => json({ ...tokens, accessToken: 'fresh' }) });
    expect(await refreshSession()).toBe(true);
    expect(tokenStore.access).toBe('fresh');
    expect(calls[0].credentials).toBe('include');
    expect(calls[0].body).toEqual({});
  });

  it('refreshSession is false when there is no valid cookie', async () => {
    mockApi({ 'POST /api/v1/auth/refresh': () => problem(401, 'unauthenticated') });
    expect(await refreshSession()).toBe(false);
    expect(tokenStore.access).toBeNull();
  });

  it('refreshes once on a 401 and retries the request with the new token', async () => {
    tokenStore.set({ accessToken: 'old' });
    const calls = mockApi({
      'POST /api/v1/auth/refresh': () => json({ ...tokens, accessToken: 'new' }),
      'GET /api/v1/me': ({ auth }) => (auth === 'Bearer new' ? json(me()) : problem(401, 'unauthenticated')),
    });
    const res = await api.GET('/api/v1/me');
    expect(res.response.status).toBe(200);
    expect(calls.map((c) => `${c.path} ${c.auth ?? '-'}`)).toEqual([
      '/api/v1/me Bearer old',
      '/api/v1/auth/refresh -',
      '/api/v1/me Bearer new',
    ]);
  });

  it('shares one refresh between requests that fail together', async () => {
    tokenStore.set({ accessToken: 'old' });
    const calls = mockApi({
      'POST /api/v1/auth/refresh': () => json({ ...tokens, accessToken: 'new' }),
      'GET /api/v1/me': ({ auth }) => (auth === 'Bearer new' ? json(me()) : problem(401, 'unauthenticated')),
    });
    await Promise.all([api.GET('/api/v1/me'), api.GET('/api/v1/me')]);
    expect(calls.filter((c) => c.path === '/api/v1/auth/refresh')).toHaveLength(1);
  });

  it('clears the token and tells the app when the refresh fails', async () => {
    tokenStore.set({ accessToken: 'old' });
    const lost = vi.fn();
    setSessionLostHandler(lost);
    mockApi({
      'POST /api/v1/auth/refresh': () => problem(401, 'unauthenticated'),
      'GET /api/v1/me': () => problem(401, 'unauthenticated'),
    });
    const res = await api.GET('/api/v1/me');
    expect(res.response.status).toBe(401);
    expect(tokenStore.access).toBeNull();
    expect(lost).toHaveBeenCalledOnce();
  });
});

describe('a reload keeps the session', () => {
  it('restores the user at startup from the cookie and lands on the role home, in the stored language', async () => {
    mockApi({
      'POST /api/v1/auth/refresh': () => json(tokens),
      'GET /api/v1/me': ({ auth }) => (auth === 'Bearer access-1' ? json(me(['Admin'], { preferredLanguage: 'EN' })) : problem(401, 'unauthenticated')),
    });
    const router = renderApp('/admin');
    expect(await screen.findByRole('heading', { name: 'Admin dashboard' })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe('/admin');
  });

  it('P3M7-1: a language picked on the device wins over the account and is saved with PATCH /me', async () => {
    await pickLanguage('ar');
    const calls = mockApi({
      'POST /api/v1/auth/refresh': () => json(tokens),
      'GET /api/v1/me': () => json(me(['Admin'], { preferredLanguage: 'EN' })),
      'PATCH /api/v1/me': () => json(me(['Admin'], { preferredLanguage: 'AR' })),
    });
    renderApp('/admin');
    await vi.waitFor(() => expect(calls.find((c) => c.method === 'PATCH')?.body).toEqual({ preferredLanguage: 'AR', fullName: null }));
    expect(document.documentElement.dir).toBe('rtl');
    expect(unsavedPick()).toBeNull();
  });

  it('without a device pick, the account language applies', async () => {
    clearUnsavedPick();
    await setLanguage('ar');
    const calls = mockApi({
      'POST /api/v1/auth/refresh': () => json(tokens),
      'GET /api/v1/me': () => json(me(['Admin'], { preferredLanguage: 'EN' })),
    });
    renderApp('/admin');
    expect(await screen.findByRole('heading', { name: 'Admin dashboard' })).toBeInTheDocument();
    expect(document.documentElement.dir).toBe('ltr');
    expect(calls.some((c) => c.method === 'PATCH')).toBe(false);
  });

  it('sends a visitor without a cookie to sign-in', async () => {
    mockApi({ 'POST /api/v1/auth/refresh': () => problem(401, 'unauthenticated') });
    const router = renderApp('/client');
    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe('/auth/sign-in');
  });

  it('sign out revokes the cookie session and drops the access token', async () => {
    const calls = mockApi({
      'POST /api/v1/auth/refresh': () => json(tokens),
      'GET /api/v1/me': () => json(me(['Client'], { preferredLanguage: 'EN' })),
      'POST /api/v1/auth/logout': () => empty(),
    });
    const { default: userEvent } = await import('@testing-library/user-event');
    renderApp('/client');
    await userEvent.click(await screen.findByRole('button', { name: 'Sign out' }));
    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument();
    expect(tokenStore.access).toBeNull();
    expect(calls.some((c) => c.path === '/api/v1/auth/logout' && c.credentials === 'include')).toBe(true);
  });
});
