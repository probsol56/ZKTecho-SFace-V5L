"use client";

import { useRouter } from "next/navigation";
import { useEffect, useMemo, useState, useTransition } from "react";
import type {
  AdmsBatchStatusResponse,
  AdmsDeviceTemplateSummary,
  Device,
  DeviceUser,
  QueueAdmsTransferResponse,
  TemplateTransferOutcome,
} from "@/lib/api";
import { StatusPill } from "@/components/ui/StatusPill";
import { EmptyState } from "@/components/ui/EmptyState";
import { TableSkeleton } from "@/components/ui/Skeleton";
import {
  connectToDeviceAction,
  getAdmsTemplateSummaryAction,
  getAdmsTransferBatchAction,
  pullAdmsTemplatesAction,
  queueAdmsTransferAction,
} from "./actions";
import { runTemplateTransfer, SessionEndedError } from "./transferStream";

const selectClasses =
  "rounded-md border border-border-strong bg-surface px-3 py-2 text-sm font-normal text-foreground disabled:cursor-not-allowed disabled:opacity-60";

type ConnectionStatus = "idle" | "connecting" | "connected" | "error";

export function TransferForm({ devices }: { devices: Device[] }) {
  const router = useRouter();
  const [sourceDeviceId, setSourceDeviceId] = useState<string>("");
  const [targetDeviceId, setTargetDeviceId] = useState<string>("");

  const [status, setStatus] = useState<ConnectionStatus>("idle");
  const [connectError, setConnectError] = useState<string | null>(null);
  const [sourceEmployees, setSourceEmployees] = useState<DeviceUser[]>([]);
  const [isConnecting, startConnecting] = useTransition();

  const [search, setSearch] = useState("");
  const [selectedIds, setSelectedIds] = useState<Set<string>>(new Set());

  const [isPending, startTransition] = useTransition();
  const [transferTotal, setTransferTotal] = useState(0);
  const [result, setResult] = useState<TemplateTransferOutcome[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  const [admsSummary, setAdmsSummary] = useState<AdmsDeviceTemplateSummary | null>(null);
  const [admsPullNotice, setAdmsPullNotice] = useState<string | null>(null);
  const [isPullingAdms, startPullingAdms] = useTransition();
  const [isQueueingAdms, startQueueingAdms] = useTransition();
  const [admsQueued, setAdmsQueued] = useState<QueueAdmsTransferResponse | null>(null);
  const [admsBatch, setAdmsBatch] = useState<AdmsBatchStatusResponse | null>(null);
  const [admsError, setAdmsError] = useState<string | null>(null);

  const admsFaceUserSet = useMemo(
    () => new Set(admsSummary?.faceUserIds ?? []),
    [admsSummary],
  );

  // Poll ADMS batch status every 3s until the target terminal acknowledges all commands.
  useEffect(() => {
    if (!admsQueued || admsQueued.queuedCommands === 0) return;
    if (admsBatch?.isComplete) return;

    let cancelled = false;
    const poll = async () => {
      try {
        const res = await getAdmsTransferBatchAction(admsQueued.batchId);
        if (!cancelled && res.ok) setAdmsBatch(res.data);
      } catch {
        // Ignore transient poll errors; next tick will retry.
      }
    };

    void poll();
    const timer = setInterval(poll, 3000);
    return () => {
      cancelled = true;
      clearInterval(timer);
    };
  }, [admsQueued, admsBatch?.isComplete]);

  // Employees shown must always match the device actually connected to - if
  // the user switches away from it, disconnects, or reconnects, the previous
  // device's list can no longer be trusted and has to be cleared or re-fetched.
  const resetConnection = () => {
    setStatus("idle");
    setConnectError(null);
    setSourceEmployees([]);
    setSelectedIds(new Set());
    setSearch("");
    setResult(null);
    setError(null);
    setAdmsSummary(null);
    setAdmsPullNotice(null);
    setAdmsQueued(null);
    setAdmsBatch(null);
    setAdmsError(null);
  };

  const handleSourceDeviceChange = (nextSourceDeviceId: string) => {
    setSourceDeviceId(nextSourceDeviceId);
    resetConnection();
    setTargetDeviceId((prev) => (prev === nextSourceDeviceId ? "" : prev));
  };

  const handleDisconnect = () => {
    resetConnection();
    setTargetDeviceId("");
  };

  const handleConnect = () => {
    if (sourceDeviceId === "") return;
    setStatus("connecting");
    setConnectError(null);
    startConnecting(async () => {
      try {
        const [users, summaryRes] = await Promise.all([
          connectToDeviceAction(Number(sourceDeviceId)),
          getAdmsTemplateSummaryAction(Number(sourceDeviceId)),
        ]);
        setSourceEmployees(users);
        setAdmsSummary(summaryRes.ok ? summaryRes.data : null);
        setStatus("connected");
      } catch (err) {
        setStatus("error");
        setConnectError(err instanceof Error ? err.message : "Could not connect to device.");
      }
    });
  };

  const handlePullAdmsFaces = () => {
    if (sourceDeviceId === "") return;
    setAdmsError(null);
    setAdmsPullNotice(null);
    startPullingAdms(async () => {
      const res = await pullAdmsTemplatesAction(Number(sourceDeviceId));
      if (!res.ok) {
        setAdmsError(res.error);
        return;
      }
      setAdmsPullNotice(
        `Queued ${res.data.queuedCommands} ADMS sync commands. Wait ~30s for the source device to poll, then click Refresh.`,
      );
      const summaryRes = await getAdmsTemplateSummaryAction(Number(sourceDeviceId));
      if (summaryRes.ok) setAdmsSummary(summaryRes.data);
    });
  };

  const handleRefreshAdmsSummary = () => {
    if (sourceDeviceId === "") return;
    setAdmsError(null);
    startPullingAdms(async () => {
      const summaryRes = await getAdmsTemplateSummaryAction(Number(sourceDeviceId));
      if (!summaryRes.ok) {
        setAdmsError(summaryRes.error);
        return;
      }
      setAdmsSummary(summaryRes.data);
    });
  };

  const handleAdmsTransfer = () => {
    setAdmsError(null);
    setAdmsQueued(null);
    setAdmsBatch(null);
    const selectedEmployees = sourceEmployees.filter((e) => selectedIds.has(e.deviceUserId));
    startQueueingAdms(async () => {
      const res = await queueAdmsTransferAction({
        sourceDeviceId: Number(sourceDeviceId),
        targetDeviceId: Number(targetDeviceId),
        employees: selectedEmployees,
      });
      if (!res.ok) {
        setAdmsError(res.error);
        return;
      }
      setAdmsQueued(res.data);
    });
  };

  const filteredEmployees = useMemo(() => {
    const term = search.trim().toLowerCase();
    if (!term) return sourceEmployees;
    return sourceEmployees.filter(
      (employee) =>
        employee.name.toLowerCase().includes(term) ||
        employee.deviceUserId.toLowerCase().includes(term) ||
        employee.cardNumber?.toLowerCase().includes(term),
    );
  }, [sourceEmployees, search]);

  const allVisibleSelected = filteredEmployees.length > 0 && filteredEmployees.every((e) => selectedIds.has(e.deviceUserId));

  const toggleEmployee = (deviceUserId: string) => {
    setSelectedIds((prev) => {
      const next = new Set(prev);
      if (next.has(deviceUserId)) {
        next.delete(deviceUserId);
      } else {
        next.add(deviceUserId);
      }
      return next;
    });
  };

  const toggleAllVisible = () => {
    setSelectedIds((prev) => {
      const next = new Set(prev);
      if (allVisibleSelected) {
        for (const employee of filteredEmployees) next.delete(employee.deviceUserId);
      } else {
        for (const employee of filteredEmployees) next.add(employee.deviceUserId);
      }
      return next;
    });
  };

  const sourceDevice = devices.find((d) => String(d.id) === sourceDeviceId);
  const targetDevices = devices.filter((d) => String(d.id) !== sourceDeviceId);
  const canSubmit = status === "connected" && targetDeviceId !== "" && selectedIds.size > 0 && !isPending;

  const handleSubmit = () => {
    setError(null);
    const selectedEmployees = sourceEmployees.filter((e) => selectedIds.has(e.deviceUserId));
    setTransferTotal(selectedEmployees.length);
    setResult([]);
    startTransition(async () => {
      try {
        await runTemplateTransfer(
          {
            sourceDeviceId: Number(sourceDeviceId),
            targetDeviceId: Number(targetDeviceId),
            employees: selectedEmployees,
          },
          (outcome) =>
            setResult((prev) => {
              const list = prev ?? [];
              const idx = list.findIndex((item) => item.deviceUserId === outcome.deviceUserId);
              if (idx === -1) return [...list, outcome];
              const next = [...list];
              next[idx] = outcome;
              return next;
            }),
        );
        setSelectedIds(new Set());
      } catch (err: unknown) {
        if (err instanceof SessionEndedError) {
          router.push("/login?expired=1");
          return;
        }
        setError(err instanceof Error ? err.message : "Transfer failed.");
      }
    });
  };

  return (
    <div className="flex flex-col gap-6">
      <ol className="flex flex-col gap-1 text-xs font-medium text-muted">
        <li>1. Connect to the source device to load who is enrolled on it.</li>
        <li>2. Select the employees to copy.</li>
        <li>3. Choose a target device and transfer.</li>
      </ol>

      <div className="flex flex-col gap-4 sm:flex-row">
        <div className="flex flex-1 flex-col gap-1.5">
          <label className="text-sm font-medium text-foreground" htmlFor="source-device">
            Source device
          </label>
          <div className="flex items-center gap-2">
            <select
              id="source-device"
              value={sourceDeviceId}
              onChange={(e) => handleSourceDeviceChange(e.target.value)}
              disabled={isConnecting}
              className={`flex-1 ${selectClasses}`}
            >
              <option value="">Select source device…</option>
              {devices.map((device) => (
                <option key={device.id} value={device.id}>
                  {device.name} ({device.ipAddress})
                </option>
              ))}
            </select>
            <button
              type="button"
              onClick={handleConnect}
              disabled={sourceDeviceId === "" || isConnecting}
              className="inline-flex shrink-0 items-center justify-center gap-2 rounded-md border border-border-strong px-4 py-2 text-sm font-medium text-foreground transition-colors hover:bg-background disabled:cursor-not-allowed disabled:opacity-60"
            >
              {isConnecting ? "Connecting…" : status === "connected" ? "Reconnect" : status === "error" ? "Retry" : "Connect"}
            </button>
            {(status === "connected" || status === "error") && (
              <button
                type="button"
                onClick={handleDisconnect}
                className="shrink-0 text-sm font-medium text-muted underline-offset-2 hover:text-foreground hover:underline"
              >
                Disconnect
              </button>
            )}
          </div>
          {status === "connected" && sourceDevice && (
            <StatusPill tone="success">Connected to {sourceDevice.name}</StatusPill>
          )}
          {status === "error" && connectError && <p className="text-sm text-danger">{connectError}</p>}
        </div>

        <label className="flex flex-1 flex-col gap-1.5 text-sm font-medium text-foreground">
          Target device
          <select
            value={targetDeviceId}
            onChange={(e) => setTargetDeviceId(e.target.value)}
            disabled={status !== "connected"}
            className={selectClasses}
          >
            <option value="">Select target device…</option>
            {targetDevices.map((device) => (
              <option key={device.id} value={device.id}>
                {device.name} ({device.ipAddress})
              </option>
            ))}
          </select>
        </label>
      </div>

      <div className="flex flex-col gap-3">
        <div className="flex items-center justify-between gap-3">
          <label className="flex flex-1 flex-col gap-1.5 text-sm font-medium text-foreground">
            Employees on source device
            <input
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              placeholder="Search by name, device user ID, or card number"
              disabled={status !== "connected"}
              className="rounded-md border border-border-strong bg-surface px-3 py-2 text-sm font-normal text-foreground placeholder:text-muted disabled:cursor-not-allowed disabled:opacity-60"
            />
          </label>
        </div>

        <div className="flex flex-wrap items-center justify-between gap-3 rounded-md border border-border bg-background px-4 py-3 text-xs">
          <div className="flex flex-col gap-0.5">
            <span className="font-medium text-foreground">
              Visible Light Face Sync (ADMS):{" "}
              {admsSummary ? `${admsSummary.totalFaceTemplates} face(s) cached` : "Connect to check"}
            </span>
            <span className="text-muted">
              SpeedFace-V5L face templates transfer via ADMS Cloud Server Setting (serial number required on both devices).
            </span>
            {admsPullNotice && <span className="text-success">{admsPullNotice}</span>}
          </div>
          {status === "connected" && (
            <div className="flex items-center gap-2">
              <button
                type="button"
                onClick={handlePullAdmsFaces}
                disabled={isPullingAdms}
                className="rounded-md border border-border-strong bg-surface px-3 py-1.5 text-xs font-medium text-foreground transition-colors hover:bg-background disabled:cursor-not-allowed disabled:opacity-60"
              >
                {isPullingAdms ? "Working…" : "Pull faces (ADMS)"}
              </button>
              <button
                type="button"
                onClick={handleRefreshAdmsSummary}
                disabled={isPullingAdms}
                className="rounded-md border border-border-strong bg-surface px-3 py-1.5 text-xs font-medium text-muted transition-colors hover:text-foreground disabled:cursor-not-allowed disabled:opacity-60"
              >
                Refresh
              </button>
            </div>
          )}
        </div>

        <div className="rounded-md border border-border">
          {status === "idle" || status === "error" ? (
            <EmptyState
              title="No device connected"
              description="Select a source device above and click Connect to load its enrolled employees."
            />
          ) : status === "connecting" ? (
            <TableSkeleton columns={4} rows={5} />
          ) : (
            <div className="max-h-96 overflow-auto">
              <table className="w-full min-w-[36rem] border-collapse text-sm">
                <thead>
                  <tr className="sticky top-0 border-b border-border bg-background text-left text-xs font-medium text-muted uppercase">
                    <th className="w-10 px-4 py-2">
                      <input
                        type="checkbox"
                        checked={allVisibleSelected}
                        onChange={toggleAllVisible}
                        disabled={filteredEmployees.length === 0}
                        aria-label="Select all visible employees"
                        className="h-4 w-4 rounded border-border-strong"
                      />
                    </th>
                    <th className="px-4 py-2">Name</th>
                    <th className="px-4 py-2">Device user ID</th>
                    <th className="px-4 py-2">Card number</th>
                    <th className="px-4 py-2 text-right">
                      {selectedIds.size} of {sourceEmployees.length} selected
                    </th>
                  </tr>
                </thead>
                <tbody>
                  {filteredEmployees.length === 0 ? (
                    <tr>
                      <td colSpan={5} className="px-4 py-6 text-center text-sm text-muted">
                        {sourceEmployees.length === 0
                          ? "No employees are enrolled on this device."
                          : "No employees match your search."}
                      </td>
                    </tr>
                  ) : (
                    filteredEmployees.map((employee) => (
                      <tr
                        key={employee.deviceUserId}
                        onClick={() => toggleEmployee(employee.deviceUserId)}
                        className="cursor-pointer border-b border-border last:border-0 hover:bg-background"
                      >
                        <td className="px-4 py-2.5">
                          <input
                            type="checkbox"
                            checked={selectedIds.has(employee.deviceUserId)}
                            onChange={() => toggleEmployee(employee.deviceUserId)}
                            onClick={(e) => e.stopPropagation()}
                            className="h-4 w-4 shrink-0 rounded border-border-strong"
                          />
                        </td>
                        <td className="px-4 py-2.5 font-medium text-foreground">{employee.name}</td>
                        <td className="px-4 py-2.5 font-mono text-xs text-muted">{employee.deviceUserId}</td>
                        <td className="px-4 py-2.5 text-xs text-muted">{employee.cardNumber ?? "—"}</td>
                        <td className="px-4 py-2.5 text-right">
                          {admsFaceUserSet.has(employee.deviceUserId) ? (
                            <StatusPill tone="success">Face (ADMS)</StatusPill>
                          ) : null}
                        </td>
                      </tr>
                    ))
                  )}
                </tbody>
              </table>
            </div>
          )}
        </div>
      </div>

      <div className="flex flex-wrap items-center gap-3">
        <button
          type="button"
          onClick={handleSubmit}
          disabled={!canSubmit}
          className="inline-flex items-center justify-center gap-2 rounded-md bg-ink px-4 py-2 text-sm font-medium text-ink-foreground transition-colors hover:bg-ink-hover disabled:cursor-not-allowed disabled:opacity-60"
        >
          {isPending
            ? result && result.length >= transferTotal && transferTotal > 0
              ? "Verifying on target…"
              : `Transferring ${result?.length ?? 0} of ${transferTotal}…`
            : `Transfer fingerprints (Direct)`}
        </button>
        <button
          type="button"
          onClick={handleAdmsTransfer}
          disabled={!canSubmit || isQueueingAdms}
          className="inline-flex items-center justify-center gap-2 rounded-md border border-border-strong bg-surface px-4 py-2 text-sm font-medium text-foreground transition-colors hover:bg-background disabled:cursor-not-allowed disabled:opacity-60"
        >
          {isQueueingAdms ? "Queueing ADMS…" : "Transfer faces (ADMS)"}
        </button>
        {error && <span className="text-sm text-danger">{error}</span>}
        {admsError && <span className="text-sm text-danger">{admsError}</span>}
      </div>

      {admsQueued && (
        <div className="flex flex-col gap-2">
          <div className="flex items-center justify-between text-xs text-muted">
            <span className="font-medium text-foreground">
              ADMS Face Transfer{" "}
              {admsBatch
                ? `(${admsBatch.succeededCommands}/${admsBatch.totalCommands} confirmed, ${admsBatch.failedCommands} failed)`
                : `(${admsQueued.queuedCommands} command(s) queued)`}
            </span>
            {admsQueued.queuedCommands > 0 && !admsBatch?.isComplete && (
              <span>Waiting for target terminal to poll /iclock/getrequest…</span>
            )}
          </div>
          <div className="rounded-md border border-border">
            <table className="w-full border-collapse text-sm">
              <thead>
                <tr className="border-b border-border-strong text-left text-xs font-medium tracking-wide text-muted uppercase">
                  <th className="px-4 py-3">Employee</th>
                  <th className="px-4 py-3">ADMS Payload</th>
                  <th className="px-4 py-3">Status</th>
                </tr>
              </thead>
              <tbody>
                {admsQueued.employees.map((emp) => {
                  const empCmds = admsBatch?.commands.filter((c) => c.deviceUserId === emp.deviceUserId) ?? [];
                  const hasFailed = empCmds.some((c) => c.status === "Failed");
                  const allDone = empCmds.length > 0 && empCmds.every((c) => c.status === "Succeeded");
                  const anySent = empCmds.some((c) => c.status === "Sent" || c.status === "Succeeded");

                  return (
                    <tr key={emp.deviceUserId} className="border-b border-border last:border-0">
                      <td className="px-4 py-3 font-medium text-foreground">{emp.employeeName}</td>
                      <td className="px-4 py-3 text-xs text-muted">
                        {emp.faceCommands > 0 || emp.fingerprintCommands > 0
                          ? `${emp.faceCommands} face(s), ${emp.fingerprintCommands} fingerprint(s)`
                          : "—"}
                      </td>
                      <td className="px-4 py-3">
                        {emp.status === "Skipped" ? (
                          <div className="flex flex-col gap-1">
                            <StatusPill tone="warning">Skipped</StatusPill>
                            {emp.error && <span className="text-xs text-muted">{emp.error}</span>}
                          </div>
                        ) : hasFailed ? (
                          <div className="flex flex-col gap-1">
                            <StatusPill tone="danger">Failed on device</StatusPill>
                            <span className="text-xs text-muted">
                              {empCmds
                                .filter((c) => c.status === "Failed")
                                .map((c) => `${c.description} (Return=${c.returnCode})`)
                                .join("; ")}
                            </span>
                          </div>
                        ) : allDone ? (
                          <StatusPill tone="success">Confirmed by device</StatusPill>
                        ) : anySent ? (
                          <StatusPill tone="neutral">Sent to device…</StatusPill>
                        ) : (
                          <StatusPill tone="neutral">Queued (waiting for poll)</StatusPill>
                        )}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {result && (
        <div className="flex flex-col gap-2">
          {isPending && (
            <div className="h-1.5 w-full overflow-hidden rounded-full bg-border" role="progressbar" aria-valuenow={result.length} aria-valuemin={0} aria-valuemax={transferTotal}>
              <div
                className="h-full rounded-full bg-ink transition-[width]"
                style={{ width: `${transferTotal > 0 ? (result.length / transferTotal) * 100 : 0}%` }}
              />
            </div>
          )}
          <div className="flex flex-wrap items-center justify-between gap-3 rounded-md border border-border bg-background px-4 py-3 text-xs">
          <div className="flex flex-col gap-0.5">
            <span className="font-medium text-foreground">
              Visible Light Face Sync (ADMS):{" "}
              {admsSummary ? `${admsSummary.totalFaceTemplates} face(s) cached` : "Connect to check"}
            </span>
            <span className="text-muted">
              SpeedFace-V5L face templates transfer via ADMS Cloud Server Setting (serial number required on both devices).
            </span>
            {admsPullNotice && <span className="text-success">{admsPullNotice}</span>}
          </div>
          {status === "connected" && (
            <div className="flex items-center gap-2">
              <button
                type="button"
                onClick={handlePullAdmsFaces}
                disabled={isPullingAdms}
                className="rounded-md border border-border-strong bg-surface px-3 py-1.5 text-xs font-medium text-foreground transition-colors hover:bg-background disabled:cursor-not-allowed disabled:opacity-60"
              >
                {isPullingAdms ? "Working…" : "Pull faces (ADMS)"}
              </button>
              <button
                type="button"
                onClick={handleRefreshAdmsSummary}
                disabled={isPullingAdms}
                className="rounded-md border border-border-strong bg-surface px-3 py-1.5 text-xs font-medium text-muted transition-colors hover:text-foreground disabled:cursor-not-allowed disabled:opacity-60"
              >
                Refresh
              </button>
            </div>
          )}
        </div>

        <div className="rounded-md border border-border">
            <table className="w-full border-collapse text-sm">
              <thead>
                <tr className="border-b border-border-strong text-left text-xs font-medium tracking-wide text-muted uppercase">
                  <th className="px-4 py-3">Employee</th>
                  <th className="px-4 py-3">Templates</th>
                  <th className="px-4 py-3">Result</th>
                </tr>
              </thead>
              <tbody>
                {result.length === 0 ? (
                  <tr>
                    <td colSpan={3} className="px-4 py-6 text-center text-sm text-muted">
                      {isPending ? "Starting transfer…" : "No employees were transferred."}
                    </td>
                  </tr>
                ) : (
                  result.map((outcome) => {
                    const hasTemplates = outcome.facesTransferred > 0 || outcome.fingerprintsTransferred > 0;
                    const faceLabel = outcome.facesTransferred === 1 ? "1 face" : `${outcome.facesTransferred} faces`;
                    const fpLabel =
                      outcome.fingerprintsTransferred === 1
                        ? "1 fingerprint"
                        : `${outcome.fingerprintsTransferred} fingerprints`;

                    return (
                      <tr key={outcome.deviceUserId} className="border-b border-border last:border-0">
                        <td className="px-4 py-3 font-medium text-foreground">{outcome.employeeName}</td>
                        <td className="px-4 py-3 text-xs text-muted">
                          {hasTemplates ? `${faceLabel}, ${fpLabel}` : "—"}
                        </td>
                        <td className="px-4 py-3">
                          {!outcome.success ? (
                            <div className="flex flex-col gap-1">
                              <StatusPill tone="danger">Failed</StatusPill>
                              {outcome.error && <span className="text-xs text-muted">{outcome.error}</span>}
                            </div>
                          ) : outcome.verified === true ? (
                            <StatusPill tone="success">Verified</StatusPill>
                          ) : outcome.verified === false ? (
                            <div className="flex flex-col gap-1">
                              <StatusPill tone="warning">Not verified</StatusPill>
                              {outcome.error && <span className="text-xs text-muted">{outcome.error}</span>}
                            </div>
                          ) : (
                            <div className="flex flex-col gap-1">
                              <StatusPill tone="success">Transferred</StatusPill>
                              {isPending && <span className="text-xs text-muted">Verifying on target…</span>}
                            </div>
                          )}
                        </td>
                      </tr>
                    );
                  })
                )}
                {isPending && result.length > 0 && result.length < transferTotal && (
                  <tr>
                    <td colSpan={3} className="px-4 py-3 text-center text-xs text-muted">
                      Transferring remaining {transferTotal - result.length}…
                    </td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>
        </div>
      )}
    </div>
  );
}
