// Mirrors UserAccountService on the API, which has the final say. Kept here so
// forms can hint and pre-check without a round trip.
export const MIN_PASSWORD_LENGTH = 10;
export const MAX_PASSWORD_LENGTH = 128;

// The checks only this side can make (the API never sees the repeat field).
export function checkNewPassword(password: string, repeat: string): string | null {
  if (password.length < MIN_PASSWORD_LENGTH) return `Password must be at least ${MIN_PASSWORD_LENGTH} characters.`;
  if (password.length > MAX_PASSWORD_LENGTH) return `Password must be at most ${MAX_PASSWORD_LENGTH} characters.`;
  if (password !== repeat) return "The two passwords do not match.";
  return null;
}
