"use server";

import { revalidatePath } from "next/cache";
import { type ActionResult, toActionError } from "@/lib/action-result";
import { createDevice, type DeviceInput, deleteDevice, syncDevice, updateDevice } from "@/lib/api";
import { DEVICE_CONNECTION_TYPES, type DeviceConnectionType } from "@/lib/device-connection";

function isConnectionType(value: string): value is DeviceConnectionType {
  return (DEVICE_CONNECTION_TYPES as readonly string[]).includes(value);
}

type ParsedDevice = { ok: true; input: DeviceInput } | { ok: false; error: string };

function parseDeviceFormData(formData: FormData): ParsedDevice {
  const name = String(formData.get("name") ?? "").trim();
  const ipAddress = String(formData.get("ipAddress") ?? "").trim();
  const port = Number(formData.get("port") ?? 4370);
  const serialNumber = String(formData.get("serialNumber") ?? "").trim();
  const locationId = Number(formData.get("locationId") ?? 0);
  const connectionType = String(formData.get("connectionType") ?? "");

  if (!name || !ipAddress) return { ok: false, error: "Name and IP address are required." };
  if (!Number.isInteger(locationId) || locationId <= 0) {
    return { ok: false, error: "Choose a location for this device." };
  }
  if (!isConnectionType(connectionType)) {
    return { ok: false, error: "Choose how this device connects." };
  }

  return {
    ok: true,
    input: { name, ipAddress, port, serialNumber: serialNumber || undefined, locationId, connectionType },
  };
}

async function saveDevice(id: number | null, formData: FormData): Promise<ActionResult> {
  const parsed = parseDeviceFormData(formData);
  if (!parsed.ok) return parsed;

  try {
    if (id === null) {
      await createDevice(parsed.input);
    } else {
      await updateDevice(id, parsed.input);
    }
  } catch (error: unknown) {
    return toActionError(error);
  }

  revalidatePath("/devices");
  revalidatePath("/locations");
  revalidatePath("/agents");
  return { ok: true };
}

export async function addDeviceAction(formData: FormData) {
  return saveDevice(null, formData);
}

export async function updateDeviceAction(id: number, formData: FormData) {
  return saveDevice(id, formData);
}

export async function deleteDeviceAction(id: number) {
  await deleteDevice(id);
  revalidatePath("/devices");
  revalidatePath("/locations");
}

export async function syncDeviceAction(id: number) {
  const result = await syncDevice(id);
  revalidatePath("/devices");
  revalidatePath("/logs");
  revalidatePath("/employees");
  return result;
}
