import Link from "next/link";
import type { ProcessJob } from "@/lib/api";
import { BUSINESS_TIME_ZONE } from "@/lib/attendance";
import { CONNECTION_LABELS } from "@/lib/device-connection";
import { JOB_STATUS, STEP_STATUS, formatRange, isJobActive } from "@/lib/process-job";
import { Card } from "@/components/ui/Card";
import { StatusPill } from "@/components/ui/StatusPill";
import { AutoRefresh } from "./AutoRefresh";

const REFRESH_MS = 3000;

function formatTime(iso: string | null): string {
  return iso ? new Date(iso).toLocaleString(undefined, { timeZone: BUSINESS_TIME_ZONE }) : "—";
}

export function JobDetail({ job }: { job: ProcessJob }) {
  const active = isJobActive(job.status);
  const status = JOB_STATUS[job.status];

  return (
    <Card className="flex flex-col gap-5 p-6">
      {active && <AutoRefresh intervalMs={REFRESH_MS} />}

      <div className="flex flex-wrap items-start justify-between gap-4">
        <div>
          <h2 className="text-base font-semibold text-foreground">
            Job #{job.id} · {formatRange(job.fromDate, job.toDate)}
          </h2>
          <p className="mt-1 text-sm text-muted">
            {job.locations.map((l) => l.name).join(", ")} ·{" "}
            {job.redownload ? "downloaded from devices first" : "recalculated from stored punches"} · started{" "}
            {formatTime(job.startedAt ?? job.createdAt)}
          </p>
        </div>
        {/* Announced as it changes, so a screen-reader user hears the job finish. */}
        <div aria-live="polite">
          <StatusPill tone={status.tone}>
            {status.label}
            {active && "…"}
          </StatusPill>
        </div>
      </div>

      {job.message && (
        <p
          className={`rounded-md px-3 py-2 text-sm ${job.status === "Failed" ? "bg-danger-soft text-danger" : "bg-gold-soft text-foreground"}`}
          role={job.status === "Failed" ? "alert" : undefined}
        >
          {job.message}
        </p>
      )}

      {job.steps.length > 0 && (
        <div className="overflow-x-auto">
          <table className="w-full border-collapse text-sm">
            <caption className="sr-only">Download result per device</caption>
            <thead>
              <tr className="border-b border-border-strong text-left text-xs font-medium tracking-wide text-muted uppercase">
                <th className="px-4 py-3">Device</th>
                <th className="px-4 py-3">Connection</th>
                <th className="px-4 py-3">Download</th>
                <th className="px-4 py-3">Details</th>
              </tr>
            </thead>
            <tbody>
              {job.steps.map((step) => (
                <tr key={step.id} className="border-b border-border last:border-0">
                  <td className="px-4 py-3 font-medium text-foreground">{step.deviceName}</td>
                  <td className="px-4 py-3 text-muted">{CONNECTION_LABELS[step.connectionType].label}</td>
                  <td className="px-4 py-3 whitespace-nowrap">
                    <StatusPill tone={STEP_STATUS[step.status].tone}>{STEP_STATUS[step.status].label}</StatusPill>
                  </td>
                  <td className="px-4 py-3 text-muted">{step.message ?? "—"}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {!active && job.status !== "Failed" && (
        <div className="flex flex-wrap items-center justify-between gap-4 border-t border-border pt-4">
          <p className="text-sm text-muted">
            {job.daysProcessed} employee-days recalculated, {job.absencesCreated}{" "}
            {job.absencesCreated === 1 ? "absence" : "absences"} recorded.
          </p>
          <Link
            href={`/attendance?date=${job.fromDate}`}
            className="text-sm font-medium text-foreground underline underline-offset-4 hover:text-muted"
          >
            View attendance for {job.fromDate}
          </Link>
        </div>
      )}
    </Card>
  );
}
