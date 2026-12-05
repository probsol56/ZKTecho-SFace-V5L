"use client";

import { useState } from "react";
import Link from "next/link";
import type { LocationOption } from "@/lib/api";
import { Modal } from "@/components/ui/Modal";
import { SubmitButton } from "@/components/ui/SubmitButton";
import { createAgentAction } from "./actions";
import { ApiKeyReveal } from "./ApiKeyReveal";

const inputClasses =
  "rounded-md border border-border-strong bg-surface px-3 py-2 text-sm font-normal text-foreground placeholder:text-muted";

type IssuedKey = { agentName: string; apiKey: string };

export function AddAgentButton({ locations }: { locations: LocationOption[] }) {
  const [open, setOpen] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [issued, setIssued] = useState<IssuedKey | null>(null);
  const defaultLocationId = locations.length === 1 ? locations[0]?.id : undefined;

  // Dropping `issued` here is what discards the key from the browser's memory.
  const handleClose = () => {
    setError(null);
    setIssued(null);
    setOpen(false);
  };

  const handleSubmit = async (formData: FormData) => {
    setError(null);
    const result = await createAgentAction(formData);
    if (result.ok) {
      setIssued({ agentName: result.agentName, apiKey: result.apiKey });
    } else {
      setError(result.error);
    }
  };

  return (
    <>
      <button
        type="button"
        onClick={() => setOpen(true)}
        className="inline-flex items-center justify-center gap-2 rounded-md bg-ink px-4 py-2 text-sm font-medium whitespace-nowrap text-ink-foreground transition-colors hover:bg-ink-hover"
      >
        Add agent
      </button>
      <Modal open={open} onClose={handleClose} title={issued ? "Agent created" : "Add a Site Agent"}>
        {issued ? (
          <ApiKeyReveal agentName={issued.agentName} apiKey={issued.apiKey} onDone={handleClose} />
        ) : locations.length === 0 ? (
          <p className="text-sm text-muted" role="alert">
            An agent is installed at a location.{" "}
            <Link href="/locations" className="font-medium text-foreground underline underline-offset-4">
              Add a location
            </Link>{" "}
            first.
          </p>
        ) : (
          <form action={handleSubmit} className="flex flex-col gap-4">
            <label className="flex flex-col gap-1.5 text-sm font-medium text-foreground">
              Name
              <input name="name" required maxLength={100} className={inputClasses} placeholder="e.g. Head office PC" />
            </label>
            <label className="flex flex-col gap-1.5 text-sm font-medium text-foreground">
              Location
              <select name="locationId" required defaultValue={defaultLocationId ?? ""} className={inputClasses}>
                <option value="" disabled>
                  Choose a location
                </option>
                {locations.map((location) => (
                  <option key={location.id} value={location.id}>
                    {location.name}
                  </option>
                ))}
              </select>
              <span className="text-xs font-normal text-muted">
                The agent reads every device at this location whose connection is set to Site Agent.
              </span>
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
              <SubmitButton pendingLabel="Creating agent…">Create agent</SubmitButton>
            </div>
          </form>
        )}
      </Modal>
    </>
  );
}
