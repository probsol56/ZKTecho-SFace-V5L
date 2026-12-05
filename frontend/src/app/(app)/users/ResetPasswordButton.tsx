"use client";

import { useState } from "react";
import { Modal } from "@/components/ui/Modal";
import type { AppUser } from "@/lib/api";
import { resetPasswordAction } from "./actions";
import { FormFooter, NewPasswordFields } from "./UserFormParts";

export function ResetPasswordButton({ user }: { user: AppUser }) {
  const [open, setOpen] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [done, setDone] = useState(false);

  const close = () => {
    setError(null);
    setOpen(false);
  };

  const handleSubmit = async (formData: FormData) => {
    setError(null);
    const result = await resetPasswordAction(user.id, formData);
    if (result.ok) {
      setDone(true);
      close();
    } else {
      setError(result.error);
    }
  };

  return (
    <>
      <button
        type="button"
        onClick={() => {
          setDone(false);
          setOpen(true);
        }}
        className="rounded-md border border-border-strong px-2.5 py-1.5 text-xs font-medium whitespace-nowrap text-foreground transition-colors hover:bg-background"
      >
        {done ? "Password reset ✓" : user.isLocked ? "Unlock / reset password" : "Reset password"}
      </button>
      <Modal open={open} onClose={close} title={`New password for ${user.displayName}`}>
        <form action={handleSubmit} className="flex flex-col gap-4">
          <p className="text-sm text-muted">
            This also unlocks the account and signs {user.displayName} out everywhere.
          </p>
          <NewPasswordFields label="New password" />
          <FormFooter error={error} onCancel={close} submitLabel="Set password" pendingLabel="Saving…" />
        </form>
      </Modal>
    </>
  );
}
