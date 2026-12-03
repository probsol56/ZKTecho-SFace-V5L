"use client";

import { useEffect, useRef, useState, useTransition } from "react";
import { TrashIcon } from "@/components/icons";
import { deleteAgentAction } from "./actions";

const CONFIRM_TIMEOUT_MS = 4000;

export function DeleteAgentButton({ agentId, agentName }: { agentId: number; agentName: string }) {
  const [confirming, setConfirming] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [isPending, startTransition] = useTransition();
  const timeoutRef = useRef<ReturnType<typeof setTimeout> | null>(null);

  useEffect(() => {
    return () => {
      if (timeoutRef.current) clearTimeout(timeoutRef.current);
    };
  }, []);

  const handleClick = () => {
    setError(null);
    if (!confirming) {
      setConfirming(true);
      timeoutRef.current = setTimeout(() => setConfirming(false), CONFIRM_TIMEOUT_MS);
      return;
    }

    if (timeoutRef.current) clearTimeout(timeoutRef.current);
    startTransition(async () => {
      const result = await deleteAgentAction(agentId);
      if (!result.ok) {
        setConfirming(false);
        setError(result.error);
      }
    });
  };

  return (
    <div className="flex items-center gap-2">
      {error && (
        <span className="max-w-xs text-xs text-danger" role="alert">
          {error}
        </span>
      )}
      <button
        type="button"
        onClick={handleClick}
        disabled={isPending}
        aria-label={confirming ? `Confirm remove ${agentName} and revoke its key` : `Remove ${agentName}`}
        title={confirming ? undefined : "Removes the agent and revokes its key. Uploaded punches are kept."}
        className={
          confirming
            ? "rounded-md border border-danger bg-danger-soft px-2.5 py-1.5 text-xs font-medium whitespace-nowrap text-danger transition-colors disabled:cursor-not-allowed disabled:opacity-60"
            : "flex h-8 w-8 items-center justify-center rounded-md text-muted transition-colors hover:bg-danger-soft hover:text-danger disabled:cursor-not-allowed disabled:opacity-60"
        }
      >
        {isPending ? "Removing…" : confirming ? "Confirm remove" : <TrashIcon className="h-4 w-4" />}
      </button>
    </div>
  );
}
