import type { Device, DeviceHealth } from "@/lib/api";
import type { StatusPillTone } from "@/components/ui/StatusPill";
import { formatRelativeTime } from "@/lib/relative-time";

export const DEVICE_HEALTH: Record<DeviceHealth, { label: string; tone: StatusPillTone }> = {
  Online: { label: "Online", tone: "success" },
  Stale: { label: "No contact", tone: "warning" },
  Unreachable: { label: "Unreachable", tone: "danger" },
  AgentOffline: { label: "Agent offline", tone: "danger" },
  Waiting: { label: "Waiting", tone: "neutral" },
  Manual: { label: "Manual sync", tone: "neutral" },
};

// Mirrors DeviceHealth.NeedsAttention on the server.
export function needsAttention(health: DeviceHealth): boolean {
  return health === "Stale" || health === "Unreachable" || health === "AgentOffline";
}

type HealthFields = Pick<Device, "health" | "connectionType" | "lastReachedAt" | "lastSyncedAt" | "lastError">;

// One line saying why a device has the status it has - what an operator acts on.
export function describeHealth(device: HealthFields): string {
  const lastHeard = device.connectionType === "Agent" ? device.lastReachedAt : device.lastSyncedAt;

  switch (device.health) {
    case "Online":
      return `Last contact ${formatRelativeTime(lastHeard).toLowerCase()}`;
    case "Stale":
      return `Nothing heard for over 15 minutes (last contact ${formatRelativeTime(lastHeard).toLowerCase()})`;
    case "Unreachable":
      return device.lastError ?? "The Site Agent could not connect to it.";
    case "AgentOffline":
      return "The Site Agent at this location is offline, so this device is not being read.";
    case "Waiting":
      return device.connectionType === "Agent"
        ? "Not reported by a Site Agent yet."
        : "The device has not contacted this server yet.";
    case "Manual":
      return "Read only when you press Sync.";
  }
}
