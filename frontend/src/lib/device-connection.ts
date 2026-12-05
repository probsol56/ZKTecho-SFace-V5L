// How a device's punches reach the server. Mirrors the backend's DeviceConnectionType.
export const DEVICE_CONNECTION_TYPES = ["Direct", "Agent", "Adms"] as const;
export type DeviceConnectionType = (typeof DEVICE_CONNECTION_TYPES)[number];

export const CONNECTION_LABELS: Record<DeviceConnectionType, { label: string; hint: string }> = {
  Agent: {
    label: "Site Agent",
    hint: "The Site Agent at this location reads the device on its local network. Use this for remote sites.",
  },
  Direct: {
    label: "Direct",
    hint: "This server connects to the device itself. Only works when the server can reach the device's IP.",
  },
  Adms: {
    label: "ADMS push",
    hint: "The device pushes to this server itself (Cloud Server Setting on the terminal).",
  },
};

// New devices default to the agent: sites are on their own networks, so the server
// can rarely reach a device directly.
export const DEFAULT_CONNECTION_TYPE: DeviceConnectionType = "Agent";

// Only a Direct device can be synced from here - for the others the server either
// cannot reach the device (Agent) or the device sends on its own (ADMS).
export function canSyncFromServer(type: DeviceConnectionType): boolean {
  return type === "Direct";
}
