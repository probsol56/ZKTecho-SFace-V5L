"use client";

import { useState } from "react";
import { EditIcon } from "@/components/icons";
import { Modal } from "@/components/ui/Modal";
import type { AppUser } from "@/lib/api";
import { updateUserAction } from "./actions";
import { FormFooter, inputClasses, labelClasses } from "./UserFormParts";

export function EditUserButton({ user, isSelf }: { user: AppUser; isSelf: boolean }) {
  const [open, setOpen] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const close = () => {
    setError(null);
    setOpen(false);
  };

  const handleSubmit = async (formData: FormData) => {
    setError(null);
    // A disabled checkbox is not submitted at all; you can never deactivate yourself.
    if (isSelf) formData.set("isActive", "on");
    const result = await updateUserAction(user.id, formData);
    if (result.ok) close();
    else setError(result.error);
  };

  return (
    <>
      <button
        type="button"
        onClick={() => setOpen(true)}
        aria-label={`Edit ${user.displayName}`}
        className="flex h-8 w-8 items-center justify-center rounded-md text-muted transition-colors hover:bg-background hover:text-foreground"
      >
        <EditIcon className="h-4 w-4" />
      </button>
      <Modal open={open} onClose={close} title={`Edit ${user.displayName}`}>
        <form action={handleSubmit} className="flex flex-col gap-4">
          <label className={labelClasses}>
            Full name
            <input name="displayName" required maxLength={100} defaultValue={user.displayName} className={inputClasses} />
          </label>
          <label className="flex items-start gap-3 text-sm text-foreground">
            <input
              type="checkbox"
              name="isActive"
              defaultChecked={user.isActive}
              disabled={isSelf}
              className="mt-0.5 h-4 w-4 rounded border-border-strong"
            />
            <span>
              <span className="font-medium">Can sign in</span>
              <span className="block text-xs text-muted">
                {isSelf
                  ? "You cannot deactivate your own account."
                  : "Unticking signs them out everywhere straight away. Their history is kept."}
              </span>
            </span>
          </label>
          <FormFooter error={error} onCancel={close} submitLabel="Save changes" pendingLabel="Saving…" />
        </form>
      </Modal>
    </>
  );
}
