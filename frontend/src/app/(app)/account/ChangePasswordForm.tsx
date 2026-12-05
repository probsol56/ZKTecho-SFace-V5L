"use client";

import { useActionState } from "react";
import { SubmitButton } from "@/components/ui/SubmitButton";
import type { ActionResult } from "@/lib/action-result";
import { inputClasses, labelClasses, NewPasswordFields } from "@/app/(app)/users/UserFormParts";
import { changePasswordAction } from "./actions";

export function ChangePasswordForm() {
  const [result, formAction] = useActionState<ActionResult | null, FormData>(changePasswordAction, null);

  return (
    // Keyed on the result so a success clears the fields.
    <form key={result?.ok ? "done" : "editing"} action={formAction} className="flex max-w-sm flex-col gap-4">
      <label className={labelClasses}>
        Current password
        <input name="currentPassword" type="password" required autoComplete="current-password" maxLength={128} className={inputClasses} />
      </label>
      <NewPasswordFields label="New password" />
      {result && !result.ok && (
        <p className="text-sm text-danger" role="alert">
          {result.error}
        </p>
      )}
      {result?.ok && (
        <p className="text-sm text-success" role="status">
          Password changed. Any other browser signed in as you has been signed out.
        </p>
      )}
      <div>
        <SubmitButton pendingLabel="Changing…">Change password</SubmitButton>
      </div>
    </form>
  );
}
