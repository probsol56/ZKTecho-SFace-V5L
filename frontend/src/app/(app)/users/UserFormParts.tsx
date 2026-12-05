"use client";

import { useId } from "react";
import { SubmitButton } from "@/components/ui/SubmitButton";
import { MAX_PASSWORD_LENGTH, MIN_PASSWORD_LENGTH } from "@/lib/password-rules";

export const inputClasses =
  "rounded-md border border-border-strong bg-surface px-3 py-2 text-sm font-normal text-foreground placeholder:text-muted";

export const labelClasses = "flex flex-col gap-1.5 text-sm font-medium text-foreground";

// "new-password" stops browsers autofilling the signed-in user's own password into
// a form that sets someone else's.
export function NewPasswordFields({ label = "Password" }: { label?: string }) {
  const hintId = useId();
  return (
    <>
      <label className={labelClasses}>
        {label}
        <input
          name="password"
          type="password"
          required
          minLength={MIN_PASSWORD_LENGTH}
          maxLength={MAX_PASSWORD_LENGTH}
          autoComplete="new-password"
          className={inputClasses}
          aria-describedby={hintId}
        />
        <span id={hintId} className="text-xs font-normal text-muted">
          At least {MIN_PASSWORD_LENGTH} characters, not containing the user name.
        </span>
      </label>
      <label className={labelClasses}>
        Repeat password
        <input
          name="repeatPassword"
          type="password"
          required
          minLength={MIN_PASSWORD_LENGTH}
          maxLength={MAX_PASSWORD_LENGTH}
          autoComplete="new-password"
          className={inputClasses}
        />
      </label>
    </>
  );
}

export function FormFooter({
  error,
  onCancel,
  submitLabel,
  pendingLabel,
}: {
  error: string | null;
  onCancel: () => void;
  submitLabel: string;
  pendingLabel: string;
}) {
  return (
    <>
      {error && (
        <p className="text-sm text-danger" role="alert">
          {error}
        </p>
      )}
      <div className="mt-2 flex justify-end gap-2">
        <button
          type="button"
          onClick={onCancel}
          className="rounded-md border border-border-strong px-4 py-2 text-sm font-medium text-foreground transition-colors hover:bg-background"
        >
          Cancel
        </button>
        <SubmitButton pendingLabel={pendingLabel}>{submitLabel}</SubmitButton>
      </div>
    </>
  );
}
