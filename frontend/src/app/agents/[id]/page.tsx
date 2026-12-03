import Link from "next/link";
import { notFound } from "next/navigation";
import {
  ApiError,
  getAgent,
  getAgentCommands,
  type AgentCommand,
  type AgentCommandStatus,
  type AgentCommandType,
  type AgentStatus,
} from "@/lib/api";
import { DEVICE_HEALTH, describeHealth, needsAttention } from "@/lib/device-health";
import { formatRelativeTime } from "@/lib/relative-time";
import { Card } from "@/components/ui/Card";
import { EmptyState } from "@/components/ui/EmptyState";
import { PageHeader } from "@/components/ui/PageHeader";
import { StatusPill, type StatusPillTone } from "@/components/ui/StatusPill";

export const dynamic = "force-dynamic";

const NOT_FOUND = 404;
const COMMAND_HISTORY = 20;

const AGENT_STATUS: Record<AgentStatus, { label: string; tone: StatusPillTone }> = {
  online: { label: "Online", tone: "success" },
  offline: { label: "Offline", tone: "danger" },
  never: { label: "Never connected", tone: "neutral" },
};

const COMMAND_STATUS: Record<AgentCommandStatus, { label: string; tone: StatusPillTone }> = {
  Pending: { label: "Queued", tone: "neutral" },
  Sent: { label: "Running", tone: "warning" },
  Succeeded: { label: "Succeeded", tone: "success" },
  Failed: { label: "Failed", tone: "danger" },
  Expired: { label: "Gave up", tone: "danger" },
};

const COMMAND_TYPE: Record<AgentCommandType, string> = {
  DownloadLogs: "Download punches",
  SyncUsers: "Sync users",
};

type Params = { id: string };

export default async function AgentDetailPage({ params }: { params: Promise<Params> }) {
  const { id: rawId } = await params;
  const id = Number(rawId);
  if (!Number.isInteger(id) || id <= 0) notFound();

  const { detail, commands } = await load(id);
  const { agent, devices } = detail;
  const status = AGENT_STATUS[agent.status];

  return (
    <div className="flex flex-col gap-8">
      <PageHeader
        title={agent.name}
        description={`Site agent for ${agent.locationName}`}
        action={
          <Link href="/agents" className="text-sm font-medium text-foreground underline underline-offset-4 hover:text-muted">
            All agents
          </Link>
        }
      />

      <Card className="flex flex-col gap-4 p-6">
        <dl className="grid grid-cols-2 gap-x-6 gap-y-4 text-sm md:grid-cols-5">
          <div>
            <dt className="text-xs font-medium tracking-wide text-muted uppercase">Status</dt>
            <dd className="mt-1">
              <StatusPill tone={status.tone}>{status.label}</StatusPill>
            </dd>
          </div>
          <div>
            <dt className="text-xs font-medium tracking-wide text-muted uppercase">Last seen</dt>
            <dd className="mt-1 text-foreground">
              {agent.lastSeenAt ? (
                <time dateTime={agent.lastSeenAt} title={new Date(agent.lastSeenAt).toLocaleString()}>
                  {formatRelativeTime(agent.lastSeenAt)}
                </time>
              ) : (
                "Never"
              )}
            </dd>
          </div>
          <div>
            <dt className="text-xs font-medium tracking-wide text-muted uppercase">Version</dt>
            <dd className="mt-1 font-mono text-foreground">{agent.agentVersion ?? "—"}</dd>
          </div>
          <div>
            <dt className="text-xs font-medium tracking-wide text-muted uppercase">Key</dt>
            <dd className="mt-1 font-mono text-foreground">{agent.keyPrefix}…</dd>
          </div>
          <div>
            <dt className="text-xs font-medium tracking-wide text-muted uppercase">Open commands</dt>
            <dd className="mt-1 font-mono text-foreground">{agent.openCommandCount}</dd>
          </div>
        </dl>

        {agent.status !== "online" && (
          <p className="rounded-md bg-danger-soft px-3 py-2 text-sm text-danger" role="alert">
            {agent.status === "never"
              ? "This agent has never connected. Install it on a PC at the site with this agent's key."
              : "This agent has not checked in for over 2 minutes. Check that the site PC is on and online, and that the “SFPL Site Agent” service is running (services.msc). Its log is in Event Viewer → Windows Logs → Application."}
          </p>
        )}
      </Card>

      <section className="flex flex-col gap-3" aria-labelledby="devices-heading">
        <h2 id="devices-heading" className="text-base font-semibold text-foreground">
          Devices
        </h2>
        <Card>
          {devices.length === 0 ? (
            <EmptyState
              title="No devices assigned"
              description={`Set a device at ${agent.locationName} to connect through Site Agent and it will appear here.`}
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
                    <th className="px-4 py-3">IP address</th>
                    <th className="px-4 py-3">Status</th>
                    <th className="px-4 py-3">Last contact</th>
                    <th className="px-4 py-3">Last punches</th>
                    <th className="px-4 py-3">Last error</th>
                  </tr>
                </thead>
                <tbody>
                  {devices.map((device) => {
                    const health = DEVICE_HEALTH[device.health];
                    return (
                      <tr
                        key={device.id}
                        className={`border-b border-border last:border-0 ${needsAttention(device.health) ? "bg-danger-soft/40" : ""}`}
                      >
                        <td className="px-4 py-3 font-medium text-foreground">{device.name}</td>
                        <td className="px-4 py-3 font-mono text-muted">
                          {device.ipAddress}:{device.port}
                        </td>
                        <td className="max-w-xs px-4 py-3">
                          <div className="flex flex-col items-start gap-1">
                            <StatusPill tone={health.tone}>{health.label}</StatusPill>
                            <span className="text-xs text-muted">{describeHealth(device)}</span>
                          </div>
                        </td>
                        <td className="px-4 py-3 whitespace-nowrap text-muted">
                          <RelativeTime iso={device.lastReachedAt} />
                        </td>
                        <td className="px-4 py-3 whitespace-nowrap text-muted">
                          <RelativeTime iso={device.lastSyncedAt} />
                        </td>
                        <td className="max-w-xs px-4 py-3 text-muted">
                          {device.lastError ? (
                            <>
                              <span className="text-foreground">{device.lastError}</span>{" "}
                              <span className="whitespace-nowrap">
                                (<RelativeTime iso={device.lastErrorAt} />)
                              </span>
                            </>
                          ) : (
                            "—"
                          )}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        </Card>
      </section>

      <section className="flex flex-col gap-3" aria-labelledby="commands-heading">
        <h2 id="commands-heading" className="text-base font-semibold text-foreground">
          Recent commands
        </h2>
        <Card>
          {commands.length === 0 ? (
            <EmptyState
              title="No commands yet"
              description="Downloads queued from the Process page for this location show up here with their result."
            />
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full border-collapse text-sm">
                <caption className="sr-only">Last {COMMAND_HISTORY} commands sent to this agent, newest first</caption>
                <thead>
                  <tr className="border-b border-border-strong text-left text-xs font-medium tracking-wide text-muted uppercase">
                    <th className="px-4 py-3">Queued</th>
                    <th className="px-4 py-3">Command</th>
                    <th className="px-4 py-3">Device</th>
                    <th className="px-4 py-3">Status</th>
                    <th className="px-4 py-3 text-right">Attempts</th>
                    <th className="px-4 py-3">Result</th>
                  </tr>
                </thead>
                <tbody>
                  {commands.map((command) => {
                    const commandStatus = COMMAND_STATUS[command.status];
                    return (
                      <tr key={command.id} className="border-b border-border last:border-0">
                        <td className="px-4 py-3 whitespace-nowrap text-muted">
                          <RelativeTime iso={command.createdAt} />
                        </td>
                        <td className="px-4 py-3 text-foreground">
                          {COMMAND_TYPE[command.type]}
                          {command.fromDate && command.toDate && (
                            <span className="block text-xs text-muted">{formatDateRange(command.fromDate, command.toDate)}</span>
                          )}
                        </td>
                        <td className="px-4 py-3 text-foreground">{command.deviceName ?? "All devices"}</td>
                        <td className="px-4 py-3 whitespace-nowrap">
                          <StatusPill tone={commandStatus.tone}>{commandStatus.label}</StatusPill>
                        </td>
                        <td className="px-4 py-3 text-right font-mono text-muted">{command.attempts}</td>
                        <td className="max-w-md px-4 py-3 text-muted">{command.resultMessage ?? "—"}</td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        </Card>
      </section>
    </div>
  );
}

function RelativeTime({ iso }: { iso: string | null }) {
  if (!iso) return <>Never</>;
  return (
    <time dateTime={iso} title={new Date(iso).toLocaleString()}>
      {formatRelativeTime(iso)}
    </time>
  );
}

function formatDateRange(from: string, to: string): string {
  return from === to ? from : `${from} – ${to}`;
}

async function load(id: number): Promise<{ detail: Awaited<ReturnType<typeof getAgent>>; commands: AgentCommand[] }> {
  try {
    const [detail, commands] = await Promise.all([getAgent(id), getAgentCommands(id, COMMAND_HISTORY)]);
    return { detail, commands };
  } catch (e: unknown) {
    if (e instanceof ApiError && e.status === NOT_FOUND) notFound();
    throw e;
  }
}
