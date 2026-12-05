import type { Metadata } from "next";
import { BrandMark } from "@/components/BrandMark";
import { LoginForm } from "./LoginForm";
import { safeReturnPath } from "./return-path";

export const metadata: Metadata = { title: "Sign in · SFPL Attendance" };

type SearchParams = { next?: string | string[]; expired?: string | string[] };

function first(value: string | string[] | undefined): string | undefined {
  return Array.isArray(value) ? value[0] : value;
}

export default async function LoginPage({ searchParams }: { searchParams: Promise<SearchParams> }) {
  const params = await searchParams;
  const returnTo = safeReturnPath(first(params.next));
  const notice = first(params.expired) ? "Your session has ended. Please sign in again." : null;

  return (
    <main className="flex min-h-screen items-center justify-center bg-background px-4 py-12">
      <div className="w-full max-w-sm">
        <div className="mb-6 flex flex-col items-center gap-3 text-center">
          <BrandMark className="h-12 w-12" />
          <div>
            <h1 className="text-xl font-semibold tracking-tight text-foreground">SFPL Attendance</h1>
            <p className="mt-1 text-sm text-muted">Sign in with your IT account.</p>
          </div>
        </div>
        <div className="rounded-lg border border-border bg-surface p-6 shadow-sm">
          <LoginForm returnTo={returnTo} notice={notice} />
        </div>
        <p className="mt-4 text-center text-xs text-muted">
          Locked out? Another IT user can reset your password on the Users page.
        </p>
      </div>
    </main>
  );
}
