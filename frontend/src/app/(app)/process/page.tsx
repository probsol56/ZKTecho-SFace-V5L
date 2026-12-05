import Link from "next/link";
import { ApiError, getLocations, getProcessJob, getProcessJobs, type LocationOption, type ProcessJob } from "@/lib/api";
import { todayInBusinessZone } from "@/lib/attendance";
import { JOB_STATUS, addDays, formatRange } from "@/lib/process-job";
import { Card } from "@/components/ui/Card";
import { EmptyState } from "@/components/ui/EmptyState";
import { PageHeader } from "@/components/ui/PageHeader";
import { StatusPill } from "@/components/ui/StatusPill";
import { JobDetail } from "./JobDetail";
import { ProcessForm } from "./ProcessForm";

export const dynamic = "force-dynamic";

const HISTORY_SIZE = 10;

type SearchParams = { job?: string };

async function loadSelectedJob(raw: string | undefined, recent: ProcessJob[]): Promise<ProcessJob | null> {
  const id = Number(raw);
  if (!Number.isInteger(id) || id <= 0) return null;

  const fromList = recent.find((j) => j.id === id);
  if (fromList) return fromList;

  try {
    return await getProcessJob(id);
  } catch (error: unknown) {
    if (error instanceof ApiError && error.status === 404) return null;
    throw error;
  }
}

export default async function ProcessPage({ searchParams }: { searchParams: Promise<SearchParams> }) {
  const params = await searchParams;
  const [allLocations, recent] = await Promise.all([getLocations(), getProcessJobs(HISTORY_SIZE)]);
  const locations: LocationOption[] = allLocations.map(({ id, name }) => ({ id, name }));
  const selected = await loadSelectedJob(params.job, recent);

  const today = todayInBusinessZone();
  // Re-processing is usually about a day that has ended - default to yesterday.
  const yesterday = addDays(today, -1);

  return (
    <div className="flex flex-col gap-8">
      <PageHeader
        title="Process attendance"
        description="Re-download a date range from the devices and recalculate attendance in one step. Today is processed automatically - use this for past days."
      />

      <Card className="p-6">
        <ProcessForm locations={locations} defaultDate={yesterday} maxDate={today} />
      </Card>

      {params.job && !selected && (
        <p className="text-sm text-muted" role="alert">
          Job #{params.job} was not found.
        </p>
      )}
      {selected && <JobDetail job={selected} />}

      <section aria-labelledby="history-heading" className="flex flex-col gap-3">
        <h2 id="history-heading" className="text-sm font-semibold text-foreground">
          Recent runs
        </h2>
        <Card>
          {recent.length === 0 ? (
            <EmptyState title="No runs yet" description="Processing runs you start appear here with their results." />
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full border-collapse text-sm">
                <thead>
                  <tr className="border-b border-border-strong text-left text-xs font-medium tracking-wide text-muted uppercase">
                    <th className="px-4 py-3">Job</th>
                    <th className="px-4 py-3">Dates</th>
                    <th className="px-4 py-3">Locations</th>
                    <th className="px-4 py-3">Result</th>
                  </tr>
                </thead>
                <tbody>
                  {recent.map((job) => (
                    <tr
                      key={job.id}
                      className={`border-b border-border last:border-0 hover:bg-background ${selected?.id === job.id ? "bg-background" : ""}`}
                    >
                      <td className="px-4 py-3">
                        <Link
                          href={`/process?job=${job.id}`}
                          aria-current={selected?.id === job.id ? "true" : undefined}
                          className="font-medium text-foreground underline-offset-4 hover:underline"
                        >
                          #{job.id}
                        </Link>
                      </td>
                      <td className="px-4 py-3 font-mono text-muted">{formatRange(job.fromDate, job.toDate)}</td>
                      <td className="px-4 py-3 text-muted">{job.locations.map((l) => l.name).join(", ")}</td>
                      <td className="px-4 py-3">
                        <StatusPill tone={JOB_STATUS[job.status].tone}>{JOB_STATUS[job.status].label}</StatusPill>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </Card>
      </section>
    </div>
  );
}
