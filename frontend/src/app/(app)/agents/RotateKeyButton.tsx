"use client";

import { useState, useTransition } from "react";
import type { SiteAgent } from "@/lib/api";
import { Modal } from "@/components/ui/Modal";
import { rotateAgentKeyAction } from "./actions";
import { ApiKeyReveal } from "./ApiKeyReveal";

type IssuedKey = { agentName: string; apiKey: string };

// Two steps on purpose: rotating cuts the installed agent off immediately, so the
// operator confirms knowing that before anything happens.
export function RotateKeyButton({ agent }: { agent: SiteAgent }) {
  const [open, setOpen] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [issued, setIssued] = useState<IssuedKey | null>(null);
  const [isPending, startTransition] = useTransition();

  const handleClose = () => {
    setError(null);
    setIssued(null);
    setOpen(false);
  };

  const handleRotate = () => {
    setError(null);
    startTransition(async () => {
      const result = await rotateAgentKeyAction(agent.id);
      if (result.ok) {
        setIssued({ agentName: result.agentName, apiKey: result.apiKey });
      } else {
        setError(result.error);
      }
    });
  };

  return (
    <>
      <button
        type="button"
        onClick={() => setOpen(true)}
        className="rounded-md border border-border-strong px-2.5 py-1.5 text-xs font-medium whitespace-nowrap text-foreground transition-colors hover:bg-background"
      >
        Rotate key
      </button>
      <Modal open={open} onClose={handleClose} title={issued ? "New key issued" : `Rotate key for ${agent.name}`}>
        {issued ? (
          <ApiKeyReveal agentName={issued.agentName} apiKey={issued.apiKey} onDone={handleClose} />
        ) : (
          <div className="flex flex-col gap-4">
            <p className="text-sm text-foreground">
              The current key (<span className="font-mono">{agent.keyPrefix}…</span>) stops working immediately. The
              agent at {agent.locationName} will stop uploading until its configuration has the new key.
            </p>
            {error && (
              <p className="text-sm text-danger" role="alert">
                {error}
              </p>
            )}
            <div className="flex justify-end gap-2">
              <button
                type="button"
                onClick={handleClose}
                className="rounded-md border border-border-strong px-4 py-2 text-sm font-medium text-foreground transition-colors hover:bg-background"
              >
                Cancel
              </button>
              <button
                type="button"
                onClick={handleRotate}
                disabled={isPending}
                className="rounded-md border border-danger bg-danger-soft px-4 py-2 text-sm font-medium text-danger transition-colors disabled:cursor-not-allowed disabled:opacity-60"
              >
                {isPending ? "Rotating…" : "Rotate key"}
              </button>
            </div>
          </div>
        )}
      </Modal>
    </>
  );
}
