// Where to go after signing in. Only same-site paths: "//evil.example" and
// "/\evil.example" are protocol-relative URLs to another site (an open redirect).
export function safeReturnPath(raw: string | undefined): string {
  if (!raw || !raw.startsWith("/") || raw.startsWith("//") || raw.startsWith("/\\")) return "/";
  if (raw.startsWith("/login")) return "/";
  return raw;
}
