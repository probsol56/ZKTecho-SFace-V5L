"use client";

import { useState } from "react";
import Link from "next/link";
import type { Device, LocationOption } from "@/lib/api";
import {
  CONNECTION_LABELS,
  DEFAULT_CONNECTION_TYPE,
  DEVICE_CONNECTION_TYPES,
  type DeviceConnectionType,
} from "@/lib/device-connection";
import { Modal } from "@/components/ui/Modal";
import { SubmitButton } from "@/components/ui/SubmitButton";
import { addDeviceAction, updateDeviceAction } from "./actions";

const inputClasses =
  "rounded-md border border-border-strong bg-surface px-3 py-2 text-sm font-normal text-foreground placeholder:text-muted";

export function DeviceFormModal({
  open,
  onClose,
  device,
  locations,
}: {
  open: boolean;
  onClose: () => void;
  device?: Device;
  locations: LocationOption[];
}) {
  const [error, setError] = useState<string | null>(null);
  const [connectionType, setConnectionType] = useState<DeviceConnectionType>(
    device?.connectionType ?? DEFAULT_CONNECTION_TYPE,
  );
  const isEditing = device !== undefined;
  // With a single location there is nothing to choose, so preselect it.
  const defaultLocationId = device?.locationId ?? (locations.length === 1 ? locations[0]?.id : undefined);

  const handleClose = () => {
    setError(null);
    onClose();
  };

  const handleSubmit = async (formData: FormData) => {
    setError(null);
    const result = device ? await updateDeviceAction(device.id, formData) : await addDeviceAction(formData);
    if (result.ok) {
      handleClose();
    } else {
      setError(result.error);
    }
  };

  return (
    <Modal open={open} onClose={handleClose} title={isEditing ? `Edit ${device.name}` : "Add a device"}>
      <form action={handleSubmit} className="flex flex-col gap-4">
        <label className="flex flex-col gap-1.5 text-sm font-medium text-foreground">
          Name
          <input
            name="name"
            required
            defaultValue={device?.name}
            className={inputClasses}
            placeholder="e.g. Main entrance"
          />
        </label>
        {locations.length === 0 ? (
          <p className="text-sm text-muted" role="alert">
            Every device belongs to a location.{" "}
            <Link href="/locations" className="font-medium text-foreground underline underline-offset-4">
              Add a location
            </Link>{" "}
            first.
          </p>
        ) : (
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
          </label>
        )}
        <label className="flex flex-col gap-1.5 text-sm font-medium text-foreground">
          Connection
          <select
            name="connectionType"
            required
            value={connectionType}
            onChange={(e) => {
              const next = DEVICE_CONNECTION_TYPES.find((t) => t === e.target.value);
              if (next) setConnectionType(next);
            }}
            aria-describedby="connection-hint"
            className={inputClasses}
          >
            {DEVICE_CONNECTION_TYPES.map((type) => (
              <option key={type} value={type}>
                {CONNECTION_LABELS[type].label}
              </option>
            ))}
          </select>
          <span id="connection-hint" className="text-xs font-normal text-muted">
            {CONNECTION_LABELS[connectionType].hint}
          </span>
        </label>
        <label className="flex flex-col gap-1.5 text-sm font-medium text-foreground">
          IP address
          <input
            name="ipAddress"
            required
            inputMode="numeric"
            defaultValue={device?.ipAddress}
            className={inputClasses}
            placeholder="e.g. 192.168.1.201"
          />
        </label>
        <label className="flex flex-col gap-1.5 text-sm font-medium text-foreground">
          Port
          <input
            name="port"
            type="number"
            inputMode="numeric"
            defaultValue={device?.port ?? 4370}
            className={inputClasses}
          />
        </label>
        <label className="flex flex-col gap-1.5 text-sm font-medium text-foreground">
          Serial number <span className="font-normal text-muted">(optional)</span>
          <input name="serialNumber" defaultValue={device?.serialNumber ?? ""} className={inputClasses} />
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
          <SubmitButton pendingLabel={isEditing ? "Saving…" : "Adding device…"}>
            {isEditing ? "Save changes" : "Add device"}
          </SubmitButton>
        </div>
      </form>
    </Modal>
  );
}
