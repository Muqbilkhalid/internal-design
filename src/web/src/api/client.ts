import createClient from 'openapi-fetch';
import type { Middleware } from 'openapi-fetch';
import type { components, paths } from './generated/schema';
import { tokenStore } from './tokens';

/**
 * RFC 9457 body. The API adds `code`, `traceId` and field `errors` as extensions (architecture §11),
 * but its generated OpenAPI ProblemDetails schema doesn't list them yet, so they are declared here.
 */
export type ProblemDetails = components['schemas']['ProblemDetails'] & {
  code?: string | null;
  traceId?: string | null;
  errors?: Record<string, string[]> | null;
  /** 403 `account_locked` (p11): until when and whom to write to. */
  lockedUntil?: string | null;
  supportEmail?: string | null;
};

/** Error thrown for non-2xx answers; carries the RFC 9457 body (`code`, `errors` by field). */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly problem: ProblemDetails | null,
  ) {
    super(problem?.title ?? `HTTP ${status}`);
  }
  get code(): string | undefined {
    return this.problem?.code ?? undefined;
  }
  get fieldErrors(): Record<string, string[]> {
    return this.problem?.errors ?? {};
  }
}

/** Empty base URL = same origin (the Vite dev proxy forwards /api to the API). */
const baseUrl = ((import.meta.env.VITE_API_BASE_URL as string | undefined) || window.location.origin).replace(/\/$/, '');

let onSessionLost: (() => void) | null = null;
/** The auth provider registers here to learn that the refresh cookie no longer works. */
export function setSessionLostHandler(handler: (() => void) | null): void {
  onSessionLost = handler;
}

let onVerifyRequired: (() => void) | null = null;
/** The router registers here: a refresh answered 403 `email_not_verified` opens the verify-email screen. */
export function setVerifyRequiredHandler(handler: (() => void) | null): void {
  onVerifyRequired = handler;
}

const fetchNow: typeof fetch = (input, init) => globalThis.fetch(input, init);

// credentials: 'include' sends and stores the HttpOnly refresh cookie (rt, path /api/v1/auth).
export const api = createClient<paths>({ baseUrl, credentials: 'include', fetch: (req) => fetchNow(req) });

let refreshing: Promise<boolean> | null = null;

/**
 * Gets a new access token with the refresh cookie (empty body; the cookie is rotated by the API).
 * Callers that need it at the same time (startup, several 401s) share one call. Resolves false
 * when there is no valid cookie or the API can't be reached.
 */
export function refreshSession(): Promise<boolean> {
  const doRefresh = async (): Promise<boolean> => {
    try {
      const { data, error, response } = await api.POST('/api/v1/auth/refresh', { body: {} as never });
      if (!data) {
        // A session from before the verify-email rule: sign out and send the user to the code screen.
        if (response.status === 403 && (error as ProblemDetails | undefined)?.code === 'email_not_verified') onVerifyRequired?.();
        return false;
      }
      tokenStore.set(data);
      return true;
    } catch {
      return false;
    }
  };
  refreshing ??= doRefresh().finally(() => {
    refreshing = null;
  });
  return refreshing;
}

const isAuthCall = (url: string) => url.includes('/api/v1/auth/');

const authMiddleware: Middleware = {
  onRequest({ request }) {
    if (tokenStore.access && !isAuthCall(request.url)) {
      request.headers.set('Authorization', `Bearer ${tokenStore.access}`);
    }
    return request;
  },
  async onResponse({ request, response }) {
    if (response.status !== 401 || isAuthCall(request.url)) return response;
    // Only a 401 with WWW-Authenticate means "token missing/expired". Without it the 401 is a business answer
    // (e.g. /me/reauth with a wrong code): retrying would send the same code again and burn a second attempt.
    if (!response.headers.has('WWW-Authenticate')) return response;
    if (await refreshSession()) {
      const retry = new Request(request, { headers: new Headers(request.headers) });
      retry.headers.set('Authorization', `Bearer ${tokenStore.access}`);
      return fetchNow(retry);
    }
    tokenStore.clear();
    onSessionLost?.();
    return response;
  },
};
api.use(authMiddleware);

/** For answers without a body (202, 204): resolves on any 2xx, throws ApiError otherwise. */
export function ensureOk(result: { error?: unknown; response: Response }): void {
  if (result.response.ok) return;
  throw new ApiError(result.response.status, (result.error as ProblemDetails | undefined) ?? null);
}

/** Unwraps an openapi-fetch result: data on success, ApiError otherwise. */
export function unwrap<T>(result: { data?: T; error?: unknown; response: Response }): T {
  if (result.data !== undefined) return result.data;
  throw new ApiError(result.response.status, (result.error as ProblemDetails | undefined) ?? null);
}
