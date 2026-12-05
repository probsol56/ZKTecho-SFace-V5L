import { getDevices, getLocations, type LocationOption } from "@/lib/api";
import { CONNECTION_LABELS, canSyncFromServer } from "@/lib/device-connection";
import { DEVICE_HEALTH, describeHealth, needsAttention } from "@/lib/device-health";
import { formatRelativeTime } from "@/lib/relative-time";
import { Avatar } from "@/components/ui/Avatar";
import { Card } from "@/components/ui/Card";
import { EmptyState } from "@/components/ui/EmptyState";
import { PageHeader } from "@/components/ui/PageHeader";
import { StatusPill } from "@/components/ui/StatusPill";
import { AddDeviceButton } from "./AddDeviceButton";
import { DeleteDeviceButton } from "./DeleteDeviceButton";
import { EditDeviceButton } from "./EditDeviceButton";
import { SyncButton } from "./SyncButton";

export const dynamic = "force-dynamic";

export default async function DevicesPage() {
  const [devices, allLocations] = await Promise.all([getDevices(), getLocations()]);
  const locations: LocationOption[] = allLocations.map(({ id, name }) => ({ id, name }));
  const attention = devices.filter((d) => needsAttention(d.health));

  return (
    <div className="flex flex-col gap-8">
      <PageHeader
        title="Devices"
        description="Manage the biometric terminals synced into this system."
        action={<AddDeviceButton locations={locations} />}
      />

      {attention.length > 0 && (
        <Card className="flex flex-col gap-3 p-5">
          <div className="flex items-center gap-3">
            <StatusPill tone="danger">Needs attention</StatusPill>
            <p className="text-sm font-medium text-foreground">
              {attention.length} {attention.length === 1 ? "device is" : "devices are"} not being read
            </p>
          </div>
          <ul className="flex flex-col gap-1 text-sm text-muted">
            {attention.map((d) => (
              <li key={d.id}>
                <span className="font-medium text-foreground">{d.name}</span> ({d.locationName}) —{" "}
                {describeHealth(d)}
              </li>
            ))}
          </ul>
        </Card>
      )}

      <Card>
        {devices.length === 0 ? (
          <EmptyState
            title="No devices yet"
            description="Add your first SpeedFace terminal to start syncing employees and attendance logs."
          />
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full border-collapse text-sm">
              <thead>
                <tr className="border-b border-border-strong text-left text-xs font-medium tracking-wide text-muted uppercase">
                  <th className="px-4 py-3">Name</th>
                  <th className="px-4 py-3">Location</th>
                  <th className="px-4 py-3">Connection</th>
                  <th className="px-4 py-3">IP address</th>
                  <th className="px-4 py-3">Status</th>
                  <th className="px-4 py-3">Last punches</th>
                  <th className="px-4 py-3">
                    <span className="sr-only">Actions</span>
                  </th>
                </tr>
              </thead>
              <tbody>
                {devices.map((device) => {
                  const health = DEVICE_HEALTH[device.health];
                  const flagged = needsAttention(device.health);
                  return (
                    <tr
                      key={device.id}
                      className={`border-b border-border last:border-0 ${flagged ? "bg-danger-soft/40 hover:bg-danger-soft/60" : "hover:bg-background"}`}
                    >
                      <td className="px-4 py-3">
                        <div className="flex items-center gap-3">
                          <Avatar label={device.name} />
                          <span className="font-medium text-foreground">{device.name}</span>
                        </div>
                      </td>
                      <td className="px-4 py-3 text-foreground">{device.locationName}</td>
                      <td className="px-4 py-3 text-muted">{CONNECTION_LABELS[device.connectionType].label}</td>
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
                        {device.lastSyncedAt ? (
                          <time dateTime={device.lastSyncedAt} title={new Date(device.lastSyncedAt).toLocaleString()}>
                            {formatRelativeTime(device.lastSyncedAt)}
                          </time>
                        ) : (
                          "Never"
                        )}
                      </td>
                      <td className="px-4 py-3">
                        <div className="flex items-center justify-end gap-2">
                          {canSyncFromServer(device.connectionType) && <SyncButton deviceId={device.id} />}
                          <EditDeviceButton device={device} locations={locations} />
                          <DeleteDeviceButton deviceId={device.id} deviceName={device.name} />
                        </div>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </Card>
    </div>
  );
}
