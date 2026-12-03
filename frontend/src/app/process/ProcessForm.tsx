"use client";

import { useActionState } from "react";
import Link from "next/link";
import type { LocationOption } from "@/lib/api";
import { SubmitButton } from "@/components/ui/SubmitButton";
import { startProcessJobAction, type StartJobState } from "./actions";

const inputClasses =
  "rounded-md border border-border-strong bg-surface px-3 py-2 text-sm font-normal text-foreground";

const INITIAL_STATE: StartJobState = { error: null };

export function ProcessForm({
  locations,
  defaultDate,
  maxDate,
}: {
  locations: LocationOption[];
  defaultDate: string;
  maxDate: string;
}) {
  const [state, formAction] = useActionState(startProcessJobAction, INITIAL_STATE);

  if (locations.length === 0) {
    return (
      <p className="text-sm text-muted">
        There is nothing to process yet.{" "}
        <Link href="/locations" className="font-medium text-foreground underline underline-offset-4">
          Add a location
        </Link>{" "}
        and its devices first.
      </p>
    );
  }

  return (
    <form action={formAction} className="flex flex-col gap-5">
      <div className="flex flex-wrap gap-4">
        <label className="flex flex-col gap-1.5 text-sm font-medium text-foreground">
          From
          <input type="date" name="from" required defaultValue={defaultDate} max={maxDate} className={inputClasses} />
        </label>
        <label className="flex flex-col gap-1.5 text-sm font-medium text-foreground">
          To
          <input type="date" name="to" required defaultValue={defaultDate} max={maxDate} className={inputClasses} />
        </label>
      </div>

      <fieldset className="flex flex-col gap-2">
        <legend className="mb-1.5 text-sm font-medium text-foreground">Locations</legend>
        <div className="flex flex-wrap gap-x-6 gap-y-2">
          {locations.map((location) => (
            <label key={location.id} className="flex items-center gap-2 text-sm text-foreground">
              <input
                type="checkbox"
                name="locationIds"
                value={location.id}
                defaultChecked
                className="h-4 w-4 rounded border-border-strong"
              />
              {location.name}
            </label>
          ))}
        </div>
      </fieldset>

      <label className="flex items-start gap-2 text-sm text-foreground">
        <input type="checkbox" name="redownload" defaultChecked className="mt-0.5 h-4 w-4 rounded border-border-strong" />
        <span>
          <span className="font-medium">Download from the devices first</span>
          <span className="block text-muted">
            Asks each site&apos;s agent to re-send these dates before processing. Turn off to only recalculate what is
            already on the server.
          </span>
        </span>
      </label>

      {state.error && (
        <p className="text-sm text-danger" role="alert">
          {state.error}
        </p>
      )}

      <div>
        <SubmitButton pendingLabel="Starting…">Process attendance</SubmitButton>
      </div>
    </form>
  );
}
