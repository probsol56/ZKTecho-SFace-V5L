import Link from "next/link";
import { getAttendanceLogs, getDevices } from "@/lib/api";
import { BUSINESS_TIME_ZONE } from "@/lib/attendance";
import { Card } from "@/components/ui/Card";
import { EmptyState } from "@/components/ui/EmptyState";
import { PageHeader } from "@/components/ui/PageHeader";
import { Pagination } from "@/components/ui/Pagination";
import { StatusPill } from "@/components/ui/StatusPill";
import { SubmitButton } from "@/components/ui/SubmitButton";

export const dynamic = "force-dynamic";

const PAGE_SIZE = 20;

type SearchParams = { deviceId?: string; from?: string; to?: string; unmatched?: string; page?: string };

function describeRange(isDefaultRange: boolean, unmatched: boolean): string | undefined {
  if (!isDefaultRange) return undefined;
  if (unmatched) {
    return "Showing every unmatched punch, of any date. Each is linked automatically once its user syncs from a device at that location.";
  }
  return "Showing today's logs. Select a date below to see previous records.";
}

export default async function LogsPage({
  searchParams,
}: {
  searchParams: Promise<SearchParams>;
}) {
  const params = await searchParams;
  const deviceId = params.deviceId ? Number(params.deviceId) : undefined;
  const page = params.page ? Math.max(1, Number(params.page)) : 1;
  const unmatched = params.unmatched === "true";

  const [logsResult, devices] = await Promise.all([
    getAttendanceLogs({ deviceId, from: params.from, to: params.to, unmatched, page, pageSize: PAGE_SIZE }),
    getDevices(),
  ]);
  const { items: logs, totalCount, totalPages } = logsResult;

  const pageHref = (targetPage: number) => {
    const query = new URLSearchParams();
    if (params.deviceId) query.set("deviceId", params.deviceId);
    if (params.from) query.set("from", params.from);
    if (params.to) query.set("to", params.to);
    if (unmatched) query.set("unmatched", "true");
    query.set("page", String(targetPage));
    return `/logs?${query.toString()}`;
  };

  const isDefaultRange = !params.from && !params.to;
  const hasFilters = Boolean(params.deviceId || params.from || params.to || unmatched);

  return (
    <div className="flex flex-col gap-8">
      <PageHeader title="Attendance logs" description={describeRange(isDefaultRange, unmatched)} />

      <Card className="p-5">
        <form className="flex flex-wrap items-end gap-4">
          <label className="flex flex-col gap-1.5 text-sm font-medium text-foreground">
            Device
            <select
              name="deviceId"
              defaultValue={params.deviceId ?? ""}
              className="rounded-md border border-border-strong bg-surface px-3 py-2 text-sm font-normal text-foreground"
            >
              <option value="">All devices</option>
              {devices.map((d) => (
                <option key={d.id} value={d.id}>
                  {d.name}
                </option>
              ))}
            </select>
          </label>
          <label className="flex flex-col gap-1.5 text-sm font-medium text-foreground">
            From
            <input
              type="date"
              name="from"
              defaultValue={params.from ?? ""}
              className="rounded-md border border-border-strong bg-surface px-3 py-2 text-sm font-normal text-foreground"
            />
          </label>
          <label className="flex flex-col gap-1.5 text-sm font-medium text-foreground">
            To
            <input
              type="date"
              name="to"
              defaultValue={params.to ?? ""}
              className="rounded-md border border-border-strong bg-surface px-3 py-2 text-sm font-normal text-foreground"
            />
          </label>
          <label className="flex items-center gap-2 py-2 text-sm font-medium text-foreground">
            <input
              type="checkbox"
              name="unmatched"
              value="true"
              defaultChecked={unmatched}
              className="h-4 w-4 rounded border-border-strong"
            />
            Unmatched only
          </label>
          <SubmitButton pendingLabel="Filtering…">Filter</SubmitButton>
          {hasFilters && (
            <Link href="/logs" className="text-sm font-medium text-muted underline underline-offset-4 hover:text-foreground">
              Clear filters
            </Link>
          )}
        </form>
      </Card>

      <Card>
        {logs.length === 0 ? (
          unmatched && !params.deviceId && isDefaultRange ? (
            <EmptyState
              title="No unmatched punches"
              description="Every stored punch belongs to a known employee."
              action={
                <Link href="/logs" className="text-sm font-medium text-foreground underline underline-offset-4 hover:text-muted">
                  Show today&apos;s logs
                </Link>
              }
            />
          ) : hasFilters ? (
            <EmptyState
              title="No logs match these filters"
              description="Try a wider date range or a different device."
              action={
                <Link href="/logs" className="text-sm font-medium text-foreground underline underline-offset-4 hover:text-muted">
                  Clear filters
                </Link>
              }
            />
          ) : (
            <EmptyState
              title="No attendance logs yet"
              description="Sync a device to start pulling attendance records."
              action={
                <Link href="/devices" className="text-sm font-medium text-foreground underline underline-offset-4 hover:text-muted">
                  Go to devices
                </Link>
              }
            />
          )
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full border-collapse text-sm">
              <thead>
                <tr className="border-b border-border-strong text-left text-xs font-medium tracking-wide text-muted uppercase">
                  <th className="px-4 py-3">Employee</th>
                  <th className="px-4 py-3">Device user ID</th>
                  <th className="px-4 py-3">Device</th>
                  <th className="px-4 py-3">Timestamp</th>
                </tr>
              </thead>
              <tbody>
                {logs.map((log) => (
                  <tr key={log.id} className="border-b border-border last:border-0 hover:bg-background">
                    <td className="px-4 py-3 font-medium text-foreground">
                      {log.employeeName ?? (
                        <span title="No employee with this user ID at the device's location yet. It is linked automatically once the user syncs.">
                          <StatusPill tone="warning">Unmatched</StatusPill>
                        </span>
                      )}
                    </td>
                    <td className="px-4 py-3 font-mono text-muted">{log.deviceUserId}</td>
                    <td className="px-4 py-3 text-muted">{log.deviceName}</td>
                    <td className="px-4 py-3 font-mono text-muted">
                      {new Date(log.timestamp).toLocaleString(undefined, { timeZone: BUSINESS_TIME_ZONE })}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>

      {totalCount > 0 && <Pagination page={page} totalPages={totalPages} buildHref={pageHref} />}
    </div>
  );
}
