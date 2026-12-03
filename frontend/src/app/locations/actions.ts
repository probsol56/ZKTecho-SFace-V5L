"use server";

import { revalidatePath } from "next/cache";
import { type ActionResult, toActionError } from "@/lib/action-result";
import { createLocation, deleteLocation, type LocationInput, updateLocation } from "@/lib/api";

const MAX_NAME_LENGTH = 100;
const MAX_ADDRESS_LENGTH = 250;

type ParsedLocation = { ok: true; input: LocationInput } | { ok: false; error: string };

function parseLocationFormData(formData: FormData): ParsedLocation {
  const name = String(formData.get("name") ?? "").trim();
  const address = String(formData.get("address") ?? "").trim();

  if (!name) return { ok: false, error: "Name is required." };
  if (name.length > MAX_NAME_LENGTH) {
    return { ok: false, error: `Name must be at most ${MAX_NAME_LENGTH} characters.` };
  }
  if (address.length > MAX_ADDRESS_LENGTH) {
    return { ok: false, error: `Address must be at most ${MAX_ADDRESS_LENGTH} characters.` };
  }

  return { ok: true, input: { name, address: address || null } };
}

// Location names show up on the devices and employees pages too.
function revalidateLocationViews() {
  revalidatePath("/locations");
  revalidatePath("/devices");
  revalidatePath("/employees");
}

async function saveLocation(id: number | null, formData: FormData): Promise<ActionResult> {
  const parsed = parseLocationFormData(formData);
  if (!parsed.ok) return parsed;

  try {
    if (id === null) {
      await createLocation(parsed.input);
    } else {
      await updateLocation(id, parsed.input);
    }
  } catch (error: unknown) {
    return toActionError(error);
  }

  revalidateLocationViews();
  return { ok: true };
}

export async function addLocationAction(formData: FormData) {
  return saveLocation(null, formData);
}

export async function updateLocationAction(id: number, formData: FormData) {
  return saveLocation(id, formData);
}

export async function deleteLocationAction(id: number): Promise<ActionResult> {
  try {
    await deleteLocation(id);
  } catch (error: unknown) {
    return toActionError(error);
  }

  revalidateLocationViews();
  return { ok: true };
}
