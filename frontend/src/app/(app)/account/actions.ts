"use server";

import { type ActionResult, toActionError } from "@/lib/action-result";
import { changePassword } from "@/lib/api";
import { checkNewPassword } from "@/lib/password-rules";

export async function changePasswordAction(_previous: ActionResult | null, formData: FormData): Promise<ActionResult> {
  const currentPassword = String(formData.get("currentPassword") ?? "");
  const newPassword = String(formData.get("password") ?? "");

  if (!currentPassword) return { ok: false, error: "Enter your current password." };
  const invalid = checkNewPassword(newPassword, String(formData.get("repeatPassword") ?? ""));
  if (invalid) return { ok: false, error: invalid };

  try {
    await changePassword({ currentPassword, newPassword });
  } catch (error: unknown) {
    return toActionError(error);
  }
  return { ok: true };
}
