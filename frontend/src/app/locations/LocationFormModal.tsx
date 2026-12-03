"use client";

import { useState } from "react";
import type { Location } from "@/lib/api";
import { Modal } from "@/components/ui/Modal";
import { SubmitButton } from "@/components/ui/SubmitButton";
import { addLocationAction, updateLocationAction } from "./actions";

const inputClasses =
  "rounded-md border border-border-strong bg-surface px-3 py-2 text-sm font-normal text-foreground placeholder:text-muted";

export function LocationFormModal({
  open,
  onClose,
  location,
}: {
  open: boolean;
  onClose: () => void;
  location?: Location;
}) {
  const [error, setError] = useState<string | null>(null);
  const isEditing = location !== undefined;

  const handleClose = () => {
    setError(null);
    onClose();
  };

  const handleSubmit = async (formData: FormData) => {
    setError(null);
    const result = location
      ? await updateLocationAction(location.id, formData)
      : await addLocationAction(formData);
    if (result.ok) {
      handleClose();
    } else {
      setError(result.error);
    }
  };

  return (
    <Modal open={open} onClose={handleClose} title={isEditing ? `Edit ${location.name}` : "Add a location"}>
      <form action={handleSubmit} className="flex flex-col gap-4">
        <label className="flex flex-col gap-1.5 text-sm font-medium text-foreground">
          Name
          <input
            name="name"
            required
            maxLength={100}
            defaultValue={location?.name}
            className={inputClasses}
            placeholder="e.g. Head office"
          />
        </label>
        <label className="flex flex-col gap-1.5 text-sm font-medium text-foreground">
          Address <span className="font-normal text-muted">(optional)</span>
          <input
            name="address"
            maxLength={250}
            defaultValue={location?.address ?? ""}
            className={inputClasses}
            placeholder="e.g. Plot 12, Tejgaon I/A, Dhaka"
          />
        </label>
        {error && (
          <p className="text-sm text-danger" role="alert">
            {error}
          </p>
        )}
        <div className="mt-2 flex justify-end gap-2">
          <button
            type="button"
            onClick={handleClose}
            className="rounded-md border border-border-strong px-4 py-2 text-sm font-medium text-foreground transition-colors hover:bg-background"
          >
            Cancel
          </button>
          <SubmitButton pendingLabel={isEditing ? "Saving…" : "Adding location…"}>
            {isEditing ? "Save changes" : "Add location"}
          </SubmitButton>
        </div>
      </form>
    </Modal>
  );
}
