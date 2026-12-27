// Server-only at runtime: apiFetch reads the session cookie through next/headers.
// Client components may import *types* from here; runtime values they need (like
// DEVICE_CONNECTION_TYPES) live in other lib modules.
import { cookies } from "next/headers";
import { redirect } from "next/navigation";
import type { DeviceConnectionType } from "@/lib/device-connection";
import { SESSION_COOKIE } from "@/lib/session-cookie";

export type { DeviceConnectionType } from "@/lib/device-connection";

export const API_BASE_URL = process.env.API_BASE_URL ?? "http://localhost:5098";

export type Device = {
  id: number;
  name: string;
  ipAddress: string;
  port: number;
  serialNumber: string | null;
  lastSyncedAt: string | null;
  locationId: number;
  locationName: string;
  connectionType: DeviceConnectionType;
  health: DeviceHealth;
  // Reported by the Site Agent; always null for Direct and ADMS devices.
  lastReachedAt: string | null;
  lastErrorAt: string | null;
  lastError: string | null;
};

// Mirrors the backend's DeviceHealthStatus (Services/DeviceHealth.cs).
export type DeviceHealth = "Online" | "Stale" | "Unreachable" | "AgentOffline" | "Waiting" | "Manual";

export type AgentStatus = "online" | "offline" | "never";

export type SiteAgent = {
  id: number;
  name: string;
  locationId: number;
  locationName: string;
  keyPrefix: string;
  createdAt: string;
  lastSeenAt: string | null;
  agentVersion: string | null;
  status: AgentStatus;
  deviceCount: number;
  devicesNeedingAttention: number;
  openCommandCount: number;
};

export type SiteAgentDetail = {
  agent: SiteAgent;
  devices: Device[];
};

export type AgentCommandType = "DownloadLogs" | "SyncUsers";

export type AgentCommandStatus = "Pending" | "Sent" | "Succeeded" | "Failed" | "Expired";

export type AgentCommand = {
  id: number;
  type: AgentCommandType;
  deviceId: number | null;
  deviceName: string | null;
  fromDate: string | null;
  toDate: string | null;
  status: AgentCommandStatus;
  attempts: number;
  createdAt: string;
  sentAt: string | null;
  completedAt: string | null;
  resultMessage: string | null;
};

// The only response that carries an agent's API key. It is not stored server-side,
// so it must be shown to the operator once and never persisted on this side either.
export type AgentKeyResult = {
  agent: SiteAgent;
  apiKey: string;
};

export type Location = {
  id: number;
  name: string;
  address: string | null;
  deviceCount: number;
  employeeCount: number;
};

// What a picker or filter needs - plain data, safe to pass to client components.
export type LocationOption = Pick<Location, "id" | "name">;

export type Employee = {
  id: number;
  deviceUserId: string;
  name: string;
  cardNumber: string | null;
  role: number;
  isActive: boolean;
  joinDate: string | null;
  locationId: number;
  locationName: string;
};

// employeeId/employeeName are null for an unmatched punch: one from a device user
// ID with no employee at that device's location yet. It is linked automatically
// once that user syncs.
export type AttendanceLogEntry = {
  id: number;
  employeeId: number | null;
  employeeName: string | null;
  deviceUserId: string;
  deviceName: string;
  timestamp: string;
  verifyMode: number;
  inOutMode: number;
};

export type SyncResult = {
  usersUpserted: number;
  logsInserted: number;
};

// A user as it actually exists on a terminal right now - not an Employee row,
// which has no per-device mapping (see backend/AttendanceApi/Models/Employee.cs).
export type DeviceUser = {
  deviceUserId: string;
  name: string;
  cardNumber: string | null;
  role: number;
};

export type TemplateTransferOutcome = {
  deviceUserId: string;
  employeeName: string;
  success: boolean;
  error: string | null;
  fingerprintsTransferred: number;
  facesTransferred: number;
  verified: boolean | null;
};

export type AdmsDeviceTemplateSummary = {
  deviceId: number;
  serialNumber: string | null;
  lastAdmsContactAt: string | null;
  totalFaceTemplates: number;
  pendingCommands: number;
  faceUserIds: string[];
};

export type AdmsTransferEmployeeStatus = {
  deviceUserId: string;
  employeeName: string;
  faceCommands: number;
  fingerprintCommands: number;
  status: string;
  error: string | null;
};

export type QueueAdmsTransferResponse = {
  batchId: string;
  queuedCommands: number;
  employees: AdmsTransferEmployeeStatus[];
};

export type AdmsCommandStatus = "Pending" | "Sent" | "Succeeded" | "Failed";

export type AdmsBatchCommandItem = {
  id: number;
  deviceUserId: string | null;
  description: string;
  status: AdmsCommandStatus;
  returnCode: number | null;
  createdAt: string;
  sentAt: string | null;
  completedAt: string | null;
};

export type AdmsBatchStatusResponse = {
  batchId: string;
  totalCommands: number;
  pendingCommands: number;
  sentCommands: number;
  succeededCommands: number;
  failedCommands: number;
  isComplete: boolean;
  commands: AdmsBatchCommandItem[];
};

export type DeviceStatusSummary = {
  id: number;
  name: string;
  ipAddress: string;
  serialNumber: string | null;
  lastSyncedAt: string | null;
  health: DeviceHealth;
  todayLogCount: number;
};

export type DashboardSummary = {
  totalDevices: number;
  onlineDevices: number;
  devicesNeedingAttention: number;
  totalEmployees: number;
  todayLogCount: number;
  unmatchedLogCount: number;
  devices: DeviceStatusSummary[];
};

export type PagedResult<T> = {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
};

// Times are returned twice: the raw UTC instant, and a "HH:mm" string already
// converted to the office timezone. Render the *Local fields - formatting the
// instant in the browser would show the viewer's timezone instead.
export type DailyAttendanceRow = {
  employeeId: number;
  employeeName: string;
  deviceUserId: string;
  status: string;
  checkInAt: string | null;
  checkOutAt: string | null;
  checkInLocal: string | null;
  checkOutLocal: string | null;
  workedMinutes: number;
  lateMinutes: number;
  punchCount: number;
};

export type DailyAttendanceSummary = {
  totalEmployees: number;
  present: number;
  late: number;
  absent: number;
  leave: number;
  pending: number;
  totalWorkedMinutes: number;
  totalLateMinutes: number;
};

export type DailyAttendanceList = {
  date: string;
  isWeekend: boolean;
  isFinalized: boolean;
  timeZoneId: string;
  summary: DailyAttendanceSummary;
  employees: PagedResult<DailyAttendanceRow>;
};

export type EmployeeMonthDay = {
  date: string;
  dayOfWeek: string;
  isWeekend: boolean;
  status: string;
  checkInLocal: string | null;
  checkOutLocal: string | null;
  workedMinutes: number;
  lateMinutes: number;
};

export type EmployeeMonthTotals = {
  presentDays: number;
  lateDays: number;
  absentDays: number;
  leaveDays: number;
  weekendDays: number;
  workingDays: number;
  totalWorkedMinutes: number;
  totalLateMinutes: number;
};

export type EmployeeMonth = {
  employeeId: number;
  employeeName: string;
  deviceUserId: string;
  month: string;
  fromDate: string;
  toDate: string;
  timeZoneId: string;
  totals: EmployeeMonthTotals;
  days: EmployeeMonthDay[];
};

export type WorkSchedule = {
  startTime: string;
  endTime: string;
  graceMinutes: number;
  weekendDays: string[];
  timeZoneId: string;
  updatedAt: string;
};

export type RecomputeResult = {
  daysProcessed: number;
  rowsWritten: number;
  rowsDeleted: number;
  absencesCreated: number;
};

export class ApiError extends Error {
  readonly status: number;
  readonly body: string;

  constructor(status: number, statusText: string, body: string) {
    super(`API request failed: ${status} ${statusText} ${body}`);
    this.name = "ApiError";
    this.status = status;
    this.body = body;
  }
}

// The Authorization header for the signed-in user's API session, if there is one.
// Also used by the Route Handler that streams template transfers.
export async function authHeaders(): Promise<Record<string, string>> {
  const token = (await cookies()).get(SESSION_COOKIE)?.value;
  return token ? { Authorization: `Bearer ${token}` } : {};
}

// Where the API sends a caller whose session has ended (idle, expired, signed out
// elsewhere, password reset). Server Actions must let this redirect through - see
// toActionError.
export const LOGIN_EXPIRED_PATH = "/login?expired=1";

async function apiFetch<T>(path: string, init?: RequestInit): Promise<T> {
  const res = await fetch(`${API_BASE_URL}${path}`, {
    ...init,
    headers: { "Content-Type": "application/json", ...(await authHeaders()), ...init?.headers },
    cache: "no-store",
  });

  if (res.status === 401) redirect(LOGIN_EXPIRED_PATH);

  if (!res.ok) {
    const body = await res.text().catch(() => "");
    throw new ApiError(res.status, res.statusText, body);
  }

  if (res.status === 204) return undefined as T;
  return res.json() as Promise<T>;
}

export function getDevices() {
  return apiFetch<Device[]>("/api/devices");
}

export function getDashboardSummary() {
  return apiFetch<DashboardSummary>("/api/dashboard/summary");
}

export type DeviceInput = {
  name: string;
  ipAddress: string;
  port: number;
  serialNumber?: string;
  locationId: number;
  connectionType: DeviceConnectionType;
};

export function createDevice(input: DeviceInput) {
  return apiFetch<Device>("/api/devices", { method: "POST", body: JSON.stringify(input) });
}

export function updateDevice(id: number, input: DeviceInput) {
  return apiFetch<Device>(`/api/devices/${id}`, { method: "PUT", body: JSON.stringify(input) });
}

export function getAgents() {
  return apiFetch<SiteAgent[]>("/api/agents");
}

export function getAgent(id: number) {
  return apiFetch<SiteAgentDetail>(`/api/agents/${id}`);
}

export function getAgentCommands(id: number, take = 20) {
  return apiFetch<AgentCommand[]>(`/api/agents/${id}/commands?take=${take}`);
}

export function createAgent(input: { name: string; locationId: number }) {
  return apiFetch<AgentKeyResult>("/api/agents", { method: "POST", body: JSON.stringify(input) });
}

export function rotateAgentKey(id: number) {
  return apiFetch<AgentKeyResult>(`/api/agents/${id}/rotate-key`, { method: "POST" });
}

export function deleteAgent(id: number) {
  return apiFetch<void>(`/api/agents/${id}`, { method: "DELETE" });
}

export type LocationInput = { name: string; address: string | null };

export function getLocations() {
  return apiFetch<Location[]>("/api/locations");
}

export function createLocation(input: LocationInput) {
  return apiFetch<Location>("/api/locations", { method: "POST", body: JSON.stringify(input) });
}

export function updateLocation(id: number, input: LocationInput) {
  return apiFetch<Location>(`/api/locations/${id}`, { method: "PUT", body: JSON.stringify(input) });
}

export function deleteLocation(id: number) {
  return apiFetch<void>(`/api/locations/${id}`, { method: "DELETE" });
}

export function deleteDevice(id: number) {
  return apiFetch<void>(`/api/devices/${id}`, { method: "DELETE" });
}

export function syncDevice(id: number) {
  return apiFetch<SyncResult>(`/api/devices/${id}/sync`, { method: "POST" });
}

export function getDeviceLiveUsers(deviceId: number) {
  return apiFetch<DeviceUser[]>(`/api/devices/${deviceId}/live-users`);
}

export function getAdmsTemplateSummary(deviceId: number) {
  return apiFetch<AdmsDeviceTemplateSummary>(`/api/devices/${deviceId}/adms-templates`);
}

export function pullAdmsTemplates(deviceId: number) {
  return apiFetch<{ queuedCommands: number }>(`/api/devices/${deviceId}/adms-pull-templates`, {
    method: "POST",
  });
}

export function queueAdmsTemplateTransfer(input: {
  sourceDeviceId: number;
  targetDeviceId: number;
  employees: DeviceUser[];
}) {
  return apiFetch<QueueAdmsTransferResponse>("/api/devices/adms-transfer-templates", {
    method: "POST",
    body: JSON.stringify(input),
  });
}

export function getAdmsTransferBatch(batchId: string) {
  return apiFetch<AdmsBatchStatusResponse>(`/api/devices/adms-transfer-batches/${encodeURIComponent(batchId)}`);
}

export function getEmployees(params: { locationId?: number; page?: number; pageSize?: number } = {}) {
  const query = new URLSearchParams();
  if (params.locationId) query.set("locationId", String(params.locationId));
  if (params.page) query.set("page", String(params.page));
  if (params.pageSize) query.set("pageSize", String(params.pageSize));

  const qs = query.toString();
  return apiFetch<PagedResult<Employee>>(`/api/employees${qs ? `?${qs}` : ""}`);
}

export function getAttendanceLogs(params: {
  deviceId?: number;
  from?: string;
  to?: string;
  unmatched?: boolean;
  page?: number;
  pageSize?: number;
}) {
  const query = new URLSearchParams();
  if (params.deviceId) query.set("deviceId", String(params.deviceId));
  if (params.from) query.set("from", params.from);
  if (params.to) query.set("to", params.to);
  if (params.unmatched) query.set("unmatched", "true");
  if (params.page) query.set("page", String(params.page));
  if (params.pageSize) query.set("pageSize", String(params.pageSize));

  const qs = query.toString();
  return apiFetch<PagedResult<AttendanceLogEntry>>(`/api/attendancelogs${qs ? `?${qs}` : ""}`);
}

export function updateEmployee(id: number, input: { name: string; isActive: boolean; joinDate: string | null }) {
  return apiFetch<Employee>(`/api/employees/${id}`, { method: "PUT", body: JSON.stringify(input) });
}

export function getDailyAttendance(params: {
  date?: string;
  status?: string;
  page?: number;
  pageSize?: number;
}) {
  const query = new URLSearchParams();
  if (params.date) query.set("date", params.date);
  if (params.status) query.set("status", params.status);
  if (params.page) query.set("page", String(params.page));
  if (params.pageSize) query.set("pageSize", String(params.pageSize));

  const qs = query.toString();
  return apiFetch<DailyAttendanceList>(`/api/attendance-days${qs ? `?${qs}` : ""}`);
}

export function getEmployeeMonth(employeeId: number, month?: string) {
  const qs = month ? `?month=${encodeURIComponent(month)}` : "";
  return apiFetch<EmployeeMonth>(`/api/attendance-days/employees/${employeeId}${qs}`);
}

export function recomputeAttendanceDays(input: { from: string; to: string; employeeIds?: number[] }) {
  return apiFetch<RecomputeResult>("/api/attendance-days/recompute", {
    method: "POST",
    body: JSON.stringify(input),
  });
}

export function getWorkSchedule() {
  return apiFetch<WorkSchedule>("/api/work-schedule");
}

export function updateWorkSchedule(input: {
  startTime: string;
  endTime: string;
  graceMinutes: number;
  weekendDays: string[];
}) {
  return apiFetch<WorkSchedule>("/api/work-schedule", { method: "PUT", body: JSON.stringify(input) });
}

export type ProcessJobStatus = "Queued" | "Downloading" | "Processing" | "Succeeded" | "Partial" | "Failed";

export type ProcessStepStatus = "Pending" | "Waiting" | "Succeeded" | "Failed" | "Skipped" | "TimedOut";

export type ProcessJobStep = {
  id: number;
  deviceName: string;
  connectionType: DeviceConnectionType;
  status: ProcessStepStatus;
  message: string | null;
};

export type ProcessJob = {
  id: number;
  fromDate: string;
  toDate: string;
  redownload: boolean;
  status: ProcessJobStatus;
  createdAt: string;
  startedAt: string | null;
  completedAt: string | null;
  message: string | null;
  daysProcessed: number;
  rowsWritten: number;
  absencesCreated: number;
  locations: { id: number; name: string }[];
  steps: ProcessJobStep[];
};

export function createProcessJob(input: { from: string; to: string; locationIds: number[]; redownload: boolean }) {
  return apiFetch<ProcessJob>("/api/process-jobs", { method: "POST", body: JSON.stringify(input) });
}

export function getProcessJobs(take = 10) {
  return apiFetch<ProcessJob[]>(`/api/process-jobs?take=${take}`);
}

export function getProcessJob(id: number) {
  return apiFetch<ProcessJob>(`/api/process-jobs/${id}`);
}

// ---- IT login ----

export type CurrentUser = {
  id: number;
  userName: string;
  displayName: string;
};

export type AppUser = CurrentUser & {
  isActive: boolean;
  isLocked: boolean;
  createdAt: string;
  lastLoginAt: string | null;
};

export type LoginSession = {
  token: string;
  expiresAt: string;
  user: CurrentUser;
};

export type LoginOutcome = { ok: true; session: LoginSession } | { ok: false; error: string };

// Not apiFetch: here a 401 means "wrong password" (or a locked account), which the
// login form shows, not "session expired, go to the login page".
export async function login(userName: string, password: string): Promise<LoginOutcome> {
  const res = await fetch(`${API_BASE_URL}/api/auth/login`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ userName, password }),
    cache: "no-store",
  });

  if (res.status === 401) {
    const reason = (await res.text().catch(() => "")).trim();
    return { ok: false, error: reason || "Wrong user name or password." };
  }
  if (!res.ok) {
    throw new ApiError(res.status, res.statusText, await res.text().catch(() => ""));
  }
  return { ok: true, session: (await res.json()) as LoginSession };
}

// Best effort and never redirects: an already-expired session is as signed out as
// it gets, and the cookie is cleared either way.
export async function logout(): Promise<void> {
  await fetch(`${API_BASE_URL}/api/auth/logout`, {
    method: "POST",
    headers: await authHeaders(),
    cache: "no-store",
  });
}

export function getCurrentUser() {
  return apiFetch<CurrentUser>("/api/auth/me");
}

export function changePassword(input: { currentPassword: string; newPassword: string }) {
  return apiFetch<void>("/api/auth/change-password", { method: "POST", body: JSON.stringify(input) });
}

export function getUsers() {
  return apiFetch<AppUser[]>("/api/users");
}

export function createUser(input: { userName: string; displayName: string; password: string }) {
  return apiFetch<AppUser>("/api/users", { method: "POST", body: JSON.stringify(input) });
}

export function updateUser(id: number, input: { displayName: string; isActive: boolean }) {
  return apiFetch<AppUser>(`/api/users/${id}`, { method: "PUT", body: JSON.stringify(input) });
}

export function resetUserPassword(id: number, password: string) {
  return apiFetch<void>(`/api/users/${id}/password`, { method: "POST", body: JSON.stringify({ password }) });
}
