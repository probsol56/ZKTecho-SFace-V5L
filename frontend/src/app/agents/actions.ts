"use server";

import { revalidatePath } from "next/cache";
import { type ActionFailure, type ActionResult, toActionError } from "@/lib/action-result";
import { createAgent, deleteAgent, rotateAgentKey } from "@/lib/api";

const MAX_NAME_LENGTH = 100;

// Carries the key back to the browser exactly once so the operator can copy it.
// It is never logged or stored here - the server only keeps its hash.
export type KeyIssuedResult = { ok: true; agentName: string; apiKey: string } | ActionFailure;

export async function createAgentAction(formData: FormData): Promise<KeyIssuedResult> {
  const name = String(formData.get("name") ?? "").trim();
  const locationId = Number(formData.get("locationId") ?? 0);

  if (!name) return { ok: false, error: "Name is required." };
  if (name.length > MAX_NAME_LENGTH) return { ok: false, error: `Name must be at most ${MAX_NAME_LENGTH} characters.` };
  if (!Number.isInteger(locationId) || locationId <= 0) {
    return { ok: false, error: "Choose the location this agent is installed at." };
  }

  try {
    const result = await createAgent({ name, locationId });
    revalidatePath("/agents");
    return { ok: true, agentName: result.agent.name, apiKey: result.apiKey };
  } catch (error: unknown) {
    return toActionError(error);
  }
}

export async function rotateAgentKeyAction(id: number): Promise<KeyIssuedResult> {
  try {
    const result = await rotateAgentKey(id);
    revalidatePath("/agents");
    return { ok: true, agentName: result.agent.name, apiKey: result.apiKey };
  } catch (error: unknown) {
    return toActionError(error);
  }
}

export async function deleteAgentAction(id: number): Promise<ActionResult> {
  try {
    await deleteAgent(id);
  } catch (error: unknown) {
    return toActionError(error);
  }

  revalidatePath("/agents");
  return { ok: true };
}
