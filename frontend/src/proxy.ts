import { type NextRequest, NextResponse } from "next/server";
import { SESSION_COOKIE } from "@/lib/session-cookie";

// Optimistic check only: is there a session cookie at all? Whether the session is
// still valid is decided by the API on every call (apiFetch redirects to /login on
// a 401), so this just spares a signed-out visitor a round trip and keeps where
// they were going.
export function proxy(request: NextRequest) {
  const { pathname, search } = request.nextUrl;
  if (pathname === "/login") return NextResponse.next();
  if (request.cookies.has(SESSION_COOKIE)) return NextResponse.next();

  const loginUrl = new URL("/login", request.url);
  if (pathname !== "/") loginUrl.searchParams.set("next", `${pathname}${search}`);
  return NextResponse.redirect(loginUrl);
}

export const config = {
  // Not static assets, and not /api/*: the Route Handlers there answer with the
  // API's own 401 rather than an HTML redirect a fetch() caller cannot use.
  // Images from public/ are skipped too: next/image fetches them without the
  // visitor's cookies, so a redirect would break the logo even when signed in.
  matcher: [
    "/((?!api/|_next/static|_next/image|favicon\\.ico|.*\\.(?:png|svg|jpg|jpeg|gif|webp|ico)$).*)",
  ],
};
