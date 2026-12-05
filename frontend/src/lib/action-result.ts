import { unstable_rethrow } from "next/navigation";
import { ApiError } from "@/lib/api";

// Server Actions return expected failures instead of throwing them: Next.js strips
// thrown error messages in production builds, so the user would only ever see a
// generic error instead of "Choose a location" or "Move its devices first".
export type ActionFailure = { ok: false; error: string };
export type ActionResult = { ok: true } | ActionFailure;

const GENERIC_ERROR = "Something went wrong. Please try again.";

// 400 and 409 responses from the API carry a plain-text, user-facing reason.
// Anything else (5xx, ProblemDetails JSON, network failure) is not safe or useful
// to show verbatim.
export function toActionError(error: unknown): ActionFailure {
  // apiFetch redirects to the login page when the session has ended. That redirect
  // is thrown, so every action's catch block lands here - rethrow it, or the user
  // would see "Something went wrong" instead of being sent to sign in again.
  unstable_rethrow(error);

  if (error instanceof ApiError && (error.status === 400 || error.status === 409)) {
    const body = error.body.trim();
    if (body && !body.startsWith("{")) return { ok: false, error: body };
  }
  return { ok: false, error: GENERIC_ERROR };
}
