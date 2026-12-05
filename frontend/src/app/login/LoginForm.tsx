"use client";

import { useActionState } from "react";
import { SubmitButton } from "@/components/ui/SubmitButton";
import { loginAction, type LoginState } from "./actions";

const inputClasses =
  "rounded-md border border-border-strong bg-surface px-3 py-2 text-sm font-normal text-foreground placeholder:text-muted";

export function LoginForm({ returnTo, notice }: { returnTo: string; notice: string | null }) {
  const [state, formAction] = useActionState<LoginState, FormData>(loginAction, { error: null, userName: "" });

  return (
    <form action={formAction} className="flex flex-col gap-4">
      <input type="hidden" name="returnTo" value={returnTo} />
      {notice && !state.error && (
        <p className="rounded-md border border-border bg-background px-3 py-2 text-sm text-muted" role="status">
          {notice}
        </p>
      )}
      <label className="flex flex-col gap-1.5 text-sm font-medium text-foreground">
        User name
        <input
          name="userName"
          required
          autoComplete="username"
          autoCapitalize="none"
          spellCheck={false}
          autoFocus
          maxLength={128}
          defaultValue={state.userName}
          className={inputClasses}
        />
      </label>
      <label className="flex flex-col gap-1.5 text-sm font-medium text-foreground">
        Password
        <input
          name="password"
          type="password"
          required
          autoComplete="current-password"
          maxLength={128}
          className={inputClasses}
        />
      </label>
      {state.error && (
        <p className="text-sm text-danger" role="alert">
          {state.error}
        </p>
      )}
      <SubmitButton pendingLabel="Signing in…">Sign in</SubmitButton>
    </form>
  );
}
