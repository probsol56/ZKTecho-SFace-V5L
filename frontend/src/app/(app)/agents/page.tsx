import Link from "next/link";
import { type AgentStatus, getAgents, getLocations, type LocationOption } from "@/lib/api";
import { formatRelativeTime } from "@/lib/relative-time";
import { Avatar } from "@/components/ui/Avatar";
import { Card } from "@/components/ui/Card";
import { EmptyState } from "@/components/ui/EmptyState";
import { PageHeader } from "@/components/ui/PageHeader";
import { StatusPill, type StatusPillTone } from "@/components/ui/StatusPill";
import { AddAgentButton } from "./AddAgentButton";
import { DeleteAgentButton } from "./DeleteAgentButton";
import { RotateKeyButton } from "./RotateKeyButton";

export const dynamic = "force-dynamic";

const STATUS: Record<AgentStatus, { label: string; tone: StatusPillTone }> = {
  online: { label: "Online", tone: "success" },
  offline: { label: "Offline", tone: "danger" },
  never: { label: "Never connected", tone: "neutral" },
};

export default async function AgentsPage() {
  const [agents, allLocations] = await Promise.all([getAgents(), getLocations()]);
  const locations: LocationOption[] = allLocations.map(({ id, name }) => ({ id, name }));

  return (
    <div className="flex flex-col gap-8">
      <PageHeader
        title="Site agents"
        description="The service installed at each site that reads its devices on the local network and uploads to this server."
        action={<AddAgentButton locations={locations} />}
      />

      <Card>
        {agents.length === 0 ? (
          <EmptyState
            title="No site agents yet"
            description="Add an agent for each site, then install it on a PC on that site's network with the key it is given."
          />
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full border-collapse text-sm">
              <thead>
                <tr className="border-b border-border-strong text-left text-xs font-medium tracking-wide text-muted uppercase">
                  <th className="px-4 py-3">Name</th>
                  <th className="px-4 py-3">Location</th>
                  <th className="px-4 py-3">Status</th>
                  <th className="px-4 py-3">Last seen</th>
                  <th className="px-4 py-3 text-right">Devices</th>
                  <th className="px-4 py-3">Version</th>
                  <th className="px-4 py-3">Key</th>
                  <th className="px-4 py-3">
                    <span className="sr-only">Actions</span>
                  </th>
                </tr>
              </thead>
              <tbody>
                {agents.map((agent) => (
                  <tr key={agent.id} className="border-b border-border last:border-0 hover:bg-background">
                    <td className="px-4 py-3">
                      <div className="flex items-center gap-3">
                        <Avatar label={agent.name} />
                        <Link
                          href={`/agents/${agent.id}`}
                          className="font-medium text-foreground underline-offset-4 hover:underline"
                        >
                          {agent.name}
                        </Link>
                      </div>
                    </td>
                    <td className="px-4 py-3 text-foreground">{agent.locationName}</td>
                    <td className="px-4 py-3">
                      <StatusPill tone={STATUS[agent.status].tone}>{STATUS[agent.status].label}</StatusPill>
                    </td>
                    <td className="px-4 py-3 text-muted">
                      {agent.lastSeenAt ? (
                        <time dateTime={agent.lastSeenAt} title={new Date(agent.lastSeenAt).toLocaleString()}>
                          {formatRelativeTime(agent.lastSeenAt)}
                        </time>
                      ) : (
                        "Never"
                      )}
                    </td>
                    <td className="px-4 py-3 text-right font-mono">
                      {agent.deviceCount === 0 ? (
                        <Link
                          href="/devices"
                          className="text-gold underline underline-offset-4"
                          title="No device at this location is set to connect through a Site Agent."
                        >
                          0
                        </Link>
                      ) : agent.devicesNeedingAttention > 0 ? (
                        <Link
                          href={`/agents/${agent.id}`}
                          className="whitespace-nowrap text-danger underline underline-offset-4"
                        >
                          {agent.devicesNeedingAttention} of {agent.deviceCount} need attention
                        </Link>
                      ) : (
                        <span className="text-foreground">{agent.deviceCount}</span>
                      )}
                    </td>
                    <td className="px-4 py-3 font-mono text-muted">{agent.agentVersion ?? "—"}</td>
                    <td className="px-4 py-3 font-mono text-muted">{agent.keyPrefix}…</td>
                    <td className="px-4 py-3">
                      <div className="flex items-center justify-end gap-2">
                        <RotateKeyButton agent={agent} />
                        <DeleteAgentButton agentId={agent.id} agentName={agent.name} />
                      </div>
                    </td>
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
