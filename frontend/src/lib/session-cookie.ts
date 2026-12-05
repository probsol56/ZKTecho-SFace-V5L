// The httpOnly cookie that holds the API session token. The browser never reads it
// and never talks to the API directly: the Next.js server forwards it as a bearer
// token (see apiFetch). The API decides whether the session is still valid - this
// side only checks that a cookie exists (proxy.ts).
export const SESSION_COOKIE = "sfpl_session";
