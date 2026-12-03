"use client";

import { useEffect, useRef, useState, useTransition } from "react";
import type { Location } from "@/lib/api";
import { TrashIcon } from "@/components/icons";
import { deleteLocationAction } from "./actions";

const CONFIRM_TIMEOUT_MS = 4000;

const iconButtonClasses =
  "flex h-8 w-8 items-center justify-center rounded-md text-muted transition-colors hover:bg-danger-soft hover:text-danger disabled:cursor-not-allowed disabled:opacity-40 disabled:hover:bg-transparent disabled:hover:text-muted";

export function DeleteLocationButton({ location }: { location: Location }) {
  const [confirming, setConfirming] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [isPending, startTransition] = useTransition();
  const timeoutRef = useRef<ReturnType<typeof setTimeout> | null>(null);

  useEffect(() => {
    return () => {
      if (timeoutRef.current) clearTimeout(timeoutRef.current);
    };
  }, []);

  // Prevent the error instead of reporting it: the API refuses to delete a location
  // that still owns devices or employees, so say why up front.
  const inUse = location.deviceCount > 0 || location.employeeCount > 0;
  if (inUse) {
    const reason = `${location.name} has ${location.deviceCount} device(s) and ${location.employeeCount} employee(s). Move them before deleting it.`;
    return (
      <span title={reason}>
        <button type="button" disabled aria-label={`Cannot delete ${location.name}: ${reason}`} className={iconButtonClasses}>
          <TrashIcon className="h-4 w-4" />
        </button>
      </span>
    );
  }

  const handleClick = () => {
    setError(null);
    if (!confirming) {
      setConfirming(true);
      timeoutRef.current = setTimeout(() => setConfirming(false), CONFIRM_TIMEOUT_MS);
      return;
    }

    if (timeoutRef.current) clearTimeout(timeoutRef.current);
    startTransition(async () => {
      const result = await deleteLocationAction(location.id);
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
        aria-label={confirming ? `Confirm delete ${location.name}` : `Delete ${location.name}`}
        className={
          confirming
            ? "rounded-md border border-danger bg-danger-soft px-2.5 py-1.5 text-xs font-medium whitespace-nowrap text-danger transition-colors disabled:cursor-not-allowed disabled:opacity-60"
            : iconButtonClasses
        }
      >
        {isPending ? "Removing…" : confirming ? "Confirm delete" : <TrashIcon className="h-4 w-4" />}
      </button>
    </div>
  );
}
