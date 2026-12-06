"use server";

import { cookies, headers } from "next/headers";
import { redirect } from "next/navigation";
import { ApiError, login, type LoginOutcome, logout } from "@/lib/api";
import { SESSION_COOKIE } from "@/lib/session-cookie";
import { safeReturnPath } from "./return-path";

export type LoginState = { error: string | null; userName: string };

const MAX_FIELD_LENGTH = 128;

// Secure cookies are only stored over HTTPS. The UI may well be served over plain
// HTTP on the office LAN, where a Secure cookie would be silently dropped and
// sign-in would loop - so mark it Secure exactly when the browser came in over HTTPS.
async function isHttpsRequest(): Promise<boolean> {
  const h = await headers();
  const forwarded = h.get("x-forwarded-proto");
  if (forwarded) return forwarded.split(",")[0]?.trim() === "https";
  return h.get("origin")?.startsWith("https://") ?? false;
}

export async function loginAction(_previous: LoginState, formData: FormData): Promise<LoginState> {
  const userName = String(formData.get("userName") ?? "").trim();
  const password = String(formData.get("password") ?? "");
  const returnTo = safeReturnPath(String(formData.get("returnTo") ?? ""));

  if (!userName || !password) return { error: "Enter your user name and password.", userName };
  if (userName.length > MAX_FIELD_LENGTH || password.length > MAX_FIELD_LENGTH) {
    return { error: "Wrong user name or password.", userName };
  }

  let outcome: LoginOutcome;
  try {
    outcome = await login(userName, password);
  } catch (error: unknown) {
    console.error("Login request failed", error instanceof Error ? error.message : error);
    // The API answered but failed (say, it cannot open its database): retrying will
    // not help, and "could not be reached" would send whoever fixes it the wrong way.
    if (error instanceof ApiError) {
      return {
        error: `The server could not sign you in (error ${error.status}). Its log in Event Viewer (source AttendanceApi) says why.`,
        userName,
      };
    }
    return { error: "The server could not be reached. Please try again.", userName };
  }
  if (!outcome.ok) return { error: outcome.error, userName };

  (await cookies()).set(SESSION_COOKIE, outcome.session.token, {
    httpOnly: true,
    secure: await isHttpsRequest(),
    sameSite: "lax",
    path: "/",
    expires: new Date(outcome.session.expiresAt),
  });

  redirect(returnTo);
}

export async function logoutAction(): Promise<void> {
  try {
    await logout();
  } catch (error: unknown) {
    // Signing out locally still works: the cookie is deleted below, and the server
    // session ends on its own after the idle timeout.
    console.error("Logout request failed", error instanceof Error ? error.message : error);
  }
  (await cookies()).delete(SESSION_COOKIE);
  redirect("/login");
}
