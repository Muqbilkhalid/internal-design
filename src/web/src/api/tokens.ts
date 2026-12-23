/**
 * The access token lives in memory only (coding-standards 3.2: nothing in localStorage).
 * The refresh token is an HttpOnly cookie that the browser keeps and JavaScript never sees; a reload
 * gets a new access token from POST /auth/refresh (see refreshSession in client.ts).
 */
let accessToken: string | null = null;

export const tokenStore = {
  get access() {
    return accessToken;
  },
  set(tokens: { accessToken: string }) {
    accessToken = tokens.accessToken;
  },
  clear() {
    accessToken = null;
  },
};
