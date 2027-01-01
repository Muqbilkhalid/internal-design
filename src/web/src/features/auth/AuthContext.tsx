import { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react';
import { getRealtime } from '../chat/realtime';
import type { ReactNode } from 'react';
import { api, refreshSession, setSessionLostHandler, setVerifyRequiredHandler } from '../../api/client';
import { tokenStore } from '../../api/tokens';
import { clearUnsavedPick, setLanguage, toApiLanguage, unsavedPick } from '../../shared/lib/i18n';
import { loadMe, logout } from './authService';
import { disableGoogleAutoSelect } from './externalProviders';
import type { AuthTokens } from './authService';
import type { SessionUser } from './roles';

interface AuthState {
  user: SessionUser | null;
  /** `loading` while the refresh cookie is being tried at startup; guards wait for `ready`. */
  status: 'loading' | 'ready';
  /** Stores the access token, loads /me, applies the user's language and returns the user. */
  completeSignIn: (tokens: Pick<AuthTokens, 'accessToken'>) => Promise<SessionUser>;
  signOut: () => Promise<void>;
  /** Merges changed profile fields (name, language) into the signed-in user. */
  updateUser: (patch: Partial<SessionUser>) => void;
  /** Saves a language picked on this device to the account (PATCH /me) when signed in; no-op otherwise. */
  saveLanguagePick: () => Promise<void>;
}

const AuthContext = createContext<AuthState | null>(null);

/**
 * P3M7-1: the language the user picks last wins. A pick not yet saved to the account replaces the account's
 * language and is saved (PATCH /me); otherwise the account's language applies. A failed save keeps the pick for later.
 */
async function reconcileLanguage(user: SessionUser): Promise<SessionUser> {
  const pick = unsavedPick();
  if (pick && pick !== user.language) {
    await setLanguage(pick);
    const { error } = await api.PATCH('/api/v1/me', { body: { preferredLanguage: toApiLanguage(pick), fullName: null } });
    if (!error) clearUnsavedPick();
    return { ...user, language: pick };
  }
  clearUnsavedPick();
  if (user.language) await setLanguage(user.language);
  return user;
}

/**
 * `initialUser` undefined = restore the session at startup with the refresh cookie (a reload keeps
 * the user signed in). Pass a user or null (tests) to skip that step.
 */
export function AuthProvider({ initialUser, children }: { initialUser?: SessionUser | null; children: ReactNode }) {
  const [user, setUser] = useState<SessionUser | null>(initialUser ?? null);
  const [status, setStatus] = useState<'loading' | 'ready'>(initialUser === undefined ? 'loading' : 'ready');

  useEffect(() => {
    if (initialUser !== undefined) return;
    let cancelled = false;
    void (async () => {
      let restored: SessionUser | null = null;
      if (await refreshSession()) {
        try {
          restored = await loadMe();
        } catch {
          tokenStore.clear();
        }
      }
      if (cancelled) return;
      if (restored) restored = await reconcileLanguage(restored);
      if (cancelled) return;
      setUser(restored);
      setStatus('ready');
    })();
    return () => {
      cancelled = true;
    };
  }, [initialUser]);

  const completeSignIn = useCallback(async (tokens: Pick<AuthTokens, 'accessToken'>) => {
    tokenStore.set(tokens);
    try {
      const next = await reconcileLanguage(await loadMe());
      setUser(next);
      return next;
    } catch (e) {
      tokenStore.clear();
      throw e;
    }
  }, []);

  const signOut = useCallback(async () => {
    setUser(null);
    disableGoogleAutoSelect(); // CR-6: the next "Continue with Google" shows the account chooser
    void getRealtime().stop(); // close the live connection before the token goes
    await logout();
  }, []);

  const updateUser = useCallback((patch: Partial<SessionUser>) => setUser((u) => (u ? { ...u, ...patch } : u)), []);

  const saveLanguagePick = useCallback(async () => {
    if (!user) return; // saved at the next sign-in
    const next = await reconcileLanguage(user);
    setUser((u) => (u ? { ...u, language: next.language } : u));
  }, [user]);

  useEffect(() => {
    setSessionLostHandler(() => {
      disableGoogleAutoSelect();
      setUser(null);
    });
    // 403 email_not_verified on refresh: the user is signed out and goes to the code screen (not looped from /auth pages).
    setVerifyRequiredHandler(() => {
      disableGoogleAutoSelect();
      setUser(null);
      if (!window.location.pathname.startsWith('/auth')) window.location.assign('/auth/verify-email');
    });
    return () => {
      setSessionLostHandler(null);
      setVerifyRequiredHandler(null);
    };
  }, []);

  const value = useMemo<AuthState>(
    () => ({ user, status, completeSignIn, signOut, updateUser, saveLanguagePick }),
    [user, status, completeSignIn, signOut, updateUser, saveLanguagePick],
  );
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

/** Like useAuth, but null outside <AuthProvider> (shared UI such as the language switch). */
export function useOptionalAuth(): AuthState | null {
  return useContext(AuthContext);
}

export function useAuth(): AuthState {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth must be used inside <AuthProvider>');
  return ctx;
}
