"use server";

import { revalidatePath } from "next/cache";
import { type ActionResult, toActionError } from "@/lib/action-result";
import { createUser, resetUserPassword, updateUser } from "@/lib/api";
import { checkNewPassword } from "@/lib/password-rules";

const MAX_USER_NAME_LENGTH = 50;
const MAX_DISPLAY_NAME_LENGTH = 100;

function field(formData: FormData, name: string): string {
  return String(formData.get(name) ?? "");
}

function checkDisplayName(displayName: string): string | null {
  if (!displayName) return "Name is required.";
  if (displayName.length > MAX_DISPLAY_NAME_LENGTH) return `Name must be at most ${MAX_DISPLAY_NAME_LENGTH} characters.`;
  return null;
}

export async function addUserAction(formData: FormData): Promise<ActionResult> {
  const userName = field(formData, "userName").trim();
  const displayName = field(formData, "displayName").trim();
  const password = field(formData, "password");

  if (!userName) return { ok: false, error: "User name is required." };
  if (userName.length > MAX_USER_NAME_LENGTH) {
    return { ok: false, error: `User name must be at most ${MAX_USER_NAME_LENGTH} characters.` };
  }
  const invalid = checkDisplayName(displayName) ?? checkNewPassword(password, field(formData, "repeatPassword"));
  if (invalid) return { ok: false, error: invalid };

  try {
    await createUser({ userName, displayName, password });
  } catch (error: unknown) {
    return toActionError(error);
  }

  revalidatePath("/users");
  return { ok: true };
}

export async function updateUserAction(id: number, formData: FormData): Promise<ActionResult> {
  const displayName = field(formData, "displayName").trim();
  const invalid = checkDisplayName(displayName);
  if (invalid) return { ok: false, error: invalid };

  try {
    await updateUser(id, { displayName, isActive: formData.get("isActive") === "on" });
  } catch (error: unknown) {
    return toActionError(error);
  }

  revalidatePath("/users");
  return { ok: true };
}

export async function resetPasswordAction(id: number, formData: FormData): Promise<ActionResult> {
  const password = field(formData, "password");
  const invalid = checkNewPassword(password, field(formData, "repeatPassword"));
  if (invalid) return { ok: false, error: invalid };

  try {
    await resetUserPassword(id, password);
  } catch (error: unknown) {
    return toActionError(error);
  }

  revalidatePath("/users");
  return { ok: true };
}
