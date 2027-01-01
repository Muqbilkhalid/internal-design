/**
 * Google and Apple web sign-in. The client IDs come from VITE_GOOGLE_CLIENT_ID / VITE_APPLE_CLIENT_ID
 * (public values, not secrets); empty = "not configured" and the buttons show that state.
 * The provider scripts are loaded on demand from the providers' own hosts (they cannot be bundled).
 */
export const googleClientId = (): string => ((import.meta.env.VITE_GOOGLE_CLIENT_ID as string | undefined) ?? '').trim();
export const appleClientId = (): string => ((import.meta.env.VITE_APPLE_CLIENT_ID as string | undefined) ?? '').trim();
const appleRedirectUri = (): string =>
  ((import.meta.env.VITE_APPLE_REDIRECT_URI as string | undefined) ?? '').trim() || `${window.location.origin}/auth/sign-in`;

const scripts = new Map<string, Promise<void>>();
export function loadScript(src: string): Promise<void> {
  let p = scripts.get(src);
  if (!p) {
    p = new Promise<void>((resolve, reject) => {
      const el = document.createElement('script');
      el.src = src;
      el.async = true;
      el.onload = () => resolve();
      el.onerror = () => {
        scripts.delete(src);
        reject(new Error(`Could not load ${src}`));
      };
      document.head.appendChild(el);
    });
    scripts.set(src, p);
  }
  return p;
}

/** Random value tied to one sign-in attempt (replay protection, checked by the API). */
export function randomNonce(): string {
  const bytes = crypto.getRandomValues(new Uint8Array(16));
  return Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
}

export async function sha256Hex(value: string): Promise<string> {
  const digest = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(value));
  return Array.from(new Uint8Array(digest), (b) => b.toString(16).padStart(2, '0')).join('');
}

interface GoogleId {
  initialize(config: { client_id: string; nonce: string; auto_select?: boolean; callback: (r: { credential: string }) => void }): void;
  disableAutoSelect?(): void;
  renderButton(el: HTMLElement, options: Record<string, unknown>): void;
}
interface AppleAuth {
  init(config: Record<string, unknown>): void;
  signIn(): Promise<{ authorization: { id_token: string } }>;
}
declare global {
  interface Window {
    google?: { accounts: { id: GoogleId } };
    AppleID?: { auth: AppleAuth };
  }
}

/** Renders Google's own button; `onToken` gets the ID token and the nonce it was issued for. */
export async function renderGoogleButton(
  el: HTMLElement,
  opts: { text: 'signin_with' | 'signup_with'; locale: string; onToken: (idToken: string, nonce: string) => void },
): Promise<void> {
  await loadScript('https://accounts.google.com/gsi/client');
  const nonce = randomNonce();
  window.google!.accounts.id.initialize({
    client_id: googleClientId(),
    nonce,
    // CR-6: never sign in automatically with the last Google account; the button opens the account chooser.
    auto_select: false,
    callback: (r) => opts.onToken(r.credential, nonce),
  });
  window.google!.accounts.id.renderButton(el, { type: 'standard', theme: 'outline', size: 'large', text: opts.text, locale: opts.locale, width: 320 });
}

/** Called on every sign-out path. Safe when the Google library was never loaded (or is blocked). */
export function disableGoogleAutoSelect(): void {
  try {
    window.google?.accounts?.id?.disableAutoSelect?.();
  } catch {
    // the library is not ours to break a sign-out
  }
}

/** Opens Apple's popup. Apple gets the SHA-256 of the nonce, the API gets the raw one (it accepts both forms). */
export async function appleSignIn(): Promise<{ idToken: string; nonce: string }> {
  await loadScript('https://appleid.cdn-apple.com/appleauth/static/jsapi/appleid/1/en_US/appleid.auth.js');
  const nonce = randomNonce();
  window.AppleID!.auth.init({
    clientId: appleClientId(),
    scope: 'name email',
    redirectURI: appleRedirectUri(),
    usePopup: true,
    nonce: await sha256Hex(nonce),
  });
  const res = await window.AppleID!.auth.signIn();
  return { idToken: res.authorization.id_token, nonce };
}
