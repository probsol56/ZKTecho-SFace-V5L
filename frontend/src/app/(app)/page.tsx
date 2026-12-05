import Link from "next/link";
import { getDashboardSummary } from "@/lib/api";
import { DEVICE_HEALTH, needsAttention } from "@/lib/device-health";
import { formatRelativeTime } from "@/lib/relative-time";
import { Card } from "@/components/ui/Card";
import { EmptyState } from "@/components/ui/EmptyState";
import { PageHeader } from "@/components/ui/PageHeader";
import { StatCard } from "@/components/ui/StatCard";
import { StatusPill } from "@/components/ui/StatusPill";
import { DeviceIcon, LogsIcon, PeopleIcon, PulseIcon } from "@/components/icons";
import { RefreshButton } from "./RefreshButton";

export const dynamic = "force-dynamic";



export default async function DashboardPage() {
  const summary = await getDashboardSummary();

  return (
    <div className="flex flex-col gap-8">
      <PageHeader
        title="Dashboard"
        description="Live status of connected terminals and today's sync activity."
        action={<RefreshButton />}
      />

      <div className="grid grid-cols-2 gap-4 md:grid-cols-3 lg:grid-cols-5">
        <StatCard label="Devices" value={summary.totalDevices} icon={<DeviceIcon className="h-5 w-5" />} />
        <StatCard
          label="Online"
          value={summary.onlineDevices}
          icon={<PulseIcon className="h-5 w-5" />}
          tone="success"
        />
        <StatCard
          label="Need attention"
          value={summary.devicesNeedingAttention}
          icon={<PulseIcon className="h-5 w-5" />}
          tone={summary.devicesNeedingAttention > 0 ? "danger" : "default"}
        />
        <StatCard label="Employees" value={summary.totalEmployees} icon={<PeopleIcon className="h-5 w-5" />} />
        <StatCard label="Logs today" value={summary.todayLogCount} icon={<LogsIcon className="h-5 w-5" />} />
      </div>

      {summary.unmatchedLogCount > 0 && (
        <Card className="flex flex-wrap items-center justify-between gap-4 p-5">
          <div className="flex items-start gap-3">
            <StatusPill tone="warning">Needs attention</StatusPill>
            <p className="text-sm text-foreground">
              {summary.unmatchedLogCount} {summary.unmatchedLogCount === 1 ? "punch is" : "punches are"} from user IDs
              with no employee at that device&apos;s location yet, so they are not in anyone&apos;s attendance. They
              link automatically once those users sync.
            </p>
          </div>
          <Link
            href="/logs?unmatched=true"
            className="text-sm font-medium whitespace-nowrap text-foreground underline underline-offset-4 hover:text-muted"
          >
            Review unmatched punches
          </Link>
        </Card>
      )}

      <Card>
        {summary.devices.length === 0 ? (
          <EmptyState
            title="No devices yet"
            description="Add a SpeedFace terminal to start seeing machine and sync status here."
            action={
              <Link href="/devices" className="text-sm font-medium text-foreground underline underline-offset-4 hover:text-muted">
                Go to devices
              </Link>
            }
          />
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full border-collapse text-sm">
              <thead>
                <tr className="border-b border-border-strong text-left text-xs font-medium tracking-wide text-muted uppercase">
                  <th className="px-4 py-3">Device</th>
                  <th className="px-4 py-3">Status</th>
                  <th className="px-4 py-3">IP address</th>
                  <th className="px-4 py-3">Last synced</th>
                  <th className="px-4 py-3">Logs today</th>
                </tr>
              </thead>
              <tbody>
                {summary.devices.map((device) => (
                  <tr
                    key={device.id}
                    className={`border-b border-border last:border-0 ${needsAttention(device.health) ? "bg-danger-soft/40 hover:bg-danger-soft/60" : "hover:bg-background"}`}
                  >
                    <td className="px-4 py-3 font-medium text-foreground">{device.name}</td>
                    <td className="px-4 py-3">
                      <StatusPill tone={DEVICE_HEALTH[device.health].tone}>
                        {DEVICE_HEALTH[device.health].label}
                      </StatusPill>
                    </td>
                    <td className="px-4 py-3 font-mono text-muted">{device.ipAddress}</td>
                    <td className="px-4 py-3 text-muted">{formatRelativeTime(device.lastSyncedAt)}</td>
                    <td className="px-4 py-3 font-mono text-muted">{device.todayLogCount}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>
    </div>
  );
}
