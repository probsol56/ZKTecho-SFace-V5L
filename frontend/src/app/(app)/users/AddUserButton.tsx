"use client";

import { useState } from "react";
import { Modal } from "@/components/ui/Modal";
import { addUserAction } from "./actions";
import { FormFooter, inputClasses, labelClasses, NewPasswordFields } from "./UserFormParts";

export function AddUserButton() {
  const [open, setOpen] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const close = () => {
    setError(null);
    setOpen(false);
  };

  const handleSubmit = async (formData: FormData) => {
    setError(null);
    const result = await addUserAction(formData);
    if (result.ok) close();
    else setError(result.error);
  };

  return (
    <>
      <button
        type="button"
        onClick={() => setOpen(true)}
        className="inline-flex items-center justify-center gap-2 rounded-md bg-ink px-4 py-2 text-sm font-medium whitespace-nowrap text-ink-foreground transition-colors hover:bg-ink-hover"
      >
        Add IT user
      </button>
      <Modal open={open} onClose={close} title="Add an IT user">
        <form action={handleSubmit} className="flex flex-col gap-4">
          <label className={labelClasses}>
            Full name
            <input name="displayName" required maxLength={100} className={inputClasses} placeholder="e.g. Rahim Uddin" />
          </label>
          <label className={labelClasses}>
            User name
            <input
              name="userName"
              required
              minLength={3}
              maxLength={50}
              pattern="[A-Za-z0-9._\-]+"
              title="Letters, digits, dots, dashes and underscores"
              autoCapitalize="none"
              spellCheck={false}
              autoComplete="off"
              className={inputClasses}
              placeholder="e.g. rahim"
            />
          </label>
          <NewPasswordFields />
          <p className="text-xs text-muted">Tell them the password in person; they can change it on their Account page.</p>
          <FormFooter error={error} onCancel={close} submitLabel="Add user" pendingLabel="Adding user…" />
        </form>
      </Modal>
    </>
  );
}
