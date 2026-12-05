"use server";

import { redirect } from "next/navigation";
import { toActionError } from "@/lib/action-result";
import { createProcessJob } from "@/lib/api";
import { MAX_PROCESS_DAYS, daysBetweenInclusive } from "@/lib/process-job";

export type StartJobState = { error: string | null };

const DATE_PATTERN = /^\d{4}-\d{2}-\d{2}$/;

// useActionState signature: the previous state is unused, the form is the input.
export async function startProcessJobAction(_previous: StartJobState, formData: FormData): Promise<StartJobState> {
  const from = String(formData.get("from") ?? "");
  const to = String(formData.get("to") ?? "");
  const locationIds = formData
    .getAll("locationIds")
    .map((value) => Number(value))
    .filter((id) => Number.isInteger(id) && id > 0);
  const redownload = formData.get("redownload") === "on";

  if (!DATE_PATTERN.test(from) || !DATE_PATTERN.test(to)) return { error: "Choose a start and end date." };
  if (to < from) return { error: "The end date must not be before the start date." };
  if (daysBetweenInclusive(from, to) > MAX_PROCESS_DAYS) {
    return { error: `Process at most ${MAX_PROCESS_DAYS} days at a time.` };
  }
  if (locationIds.length === 0) return { error: "Choose at least one location." };

  let jobId: number;
  try {
    const job = await createProcessJob({ from, to, locationIds, redownload });
    jobId = job.id;
  } catch (error: unknown) {
    return { error: toActionError(error).error };
  }

  // Outside the try: redirect() works by throwing, and must not be caught.
  redirect(`/process?job=${jobId}`);
}
