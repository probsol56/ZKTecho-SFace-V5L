import type { StatusPillTone } from "@/components/ui/StatusPill";
import type { ProcessJobStatus, ProcessStepStatus } from "@/lib/api";

// Matches ProcessJobService.MaxDays on the server.
export const MAX_PROCESS_DAYS = 31;

export const JOB_STATUS: Record<ProcessJobStatus, { label: string; tone: StatusPillTone }> = {
  Queued: { label: "Queued", tone: "neutral" },
  Downloading: { label: "Downloading", tone: "warning" },
  Processing: { label: "Processing", tone: "warning" },
  Succeeded: { label: "Done", tone: "success" },
  Partial: { label: "Done with problems", tone: "warning" },
  Failed: { label: "Failed", tone: "danger" },
};

export const STEP_STATUS: Record<ProcessStepStatus, { label: string; tone: StatusPillTone }> = {
  Pending: { label: "Pending", tone: "neutral" },
  Waiting: { label: "Waiting for agent", tone: "warning" },
  Succeeded: { label: "Downloaded", tone: "success" },
  Failed: { label: "Not downloaded", tone: "danger" },
  Skipped: { label: "Skipped", tone: "neutral" },
  TimedOut: { label: "Timed out", tone: "danger" },
};

export function isJobActive(status: ProcessJobStatus): boolean {
  return status === "Queued" || status === "Downloading" || status === "Processing";
}

// Date-only arithmetic on "yyyy-MM-dd" strings, in UTC so no local DST or offset
// can shift the day.
export function addDays(date: string, days: number): string {
  const d = new Date(`${date}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() + days);
  return d.toISOString().slice(0, 10);
}

export function daysBetweenInclusive(from: string, to: string): number {
  const ms = Date.parse(`${to}T00:00:00Z`) - Date.parse(`${from}T00:00:00Z`);
  return Math.round(ms / 86_400_000) + 1;
}

export function formatRange(from: string, to: string): string {
  return from === to ? from : `${from} – ${to}`;
}
