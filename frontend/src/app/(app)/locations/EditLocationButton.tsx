"use client";

import { useState } from "react";
import type { Location } from "@/lib/api";
import { EditIcon } from "@/components/icons";
import { LocationFormModal } from "./LocationFormModal";

export function EditLocationButton({ location }: { location: Location }) {
  const [open, setOpen] = useState(false);

  return (
    <>
      <button
        type="button"
        onClick={() => setOpen(true)}
        aria-label={`Edit ${location.name}`}
        className="flex h-8 w-8 items-center justify-center rounded-md text-muted transition-colors hover:bg-background hover:text-foreground"
      >
        <EditIcon className="h-4 w-4" />
      </button>
      <LocationFormModal open={open} onClose={() => setOpen(false)} location={location} />
    </>
  );
}
