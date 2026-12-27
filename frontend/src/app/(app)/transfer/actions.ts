"use server";

import { type ActionFailure, toActionError } from "@/lib/action-result";
import {
  getAdmsTemplateSummary,
  getAdmsTransferBatch,
  getDeviceLiveUsers,
  pullAdmsTemplates,
  queueAdmsTemplateTransfer,
  type AdmsBatchStatusResponse,
  type AdmsDeviceTemplateSummary,
  type DeviceUser,
  type QueueAdmsTransferResponse,
} from "@/lib/api";

export type ActionDataResult<T> = { ok: true; data: T } | ActionFailure;

export async function connectToDeviceAction(deviceId: number): Promise<DeviceUser[]> {
  return getDeviceLiveUsers(deviceId);
}

export async function getAdmsTemplateSummaryAction(
  deviceId: number,
): Promise<ActionDataResult<AdmsDeviceTemplateSummary>> {
  try {
    return { ok: true, data: await getAdmsTemplateSummary(deviceId) };
  } catch (error) {
    return toActionError(error);
  }
}

export async function pullAdmsTemplatesAction(
  deviceId: number,
): Promise<ActionDataResult<{ queuedCommands: number }>> {
  try {
    return { ok: true, data: await pullAdmsTemplates(deviceId) };
  } catch (error) {
    return toActionError(error);
  }
}

export async function queueAdmsTransferAction(input: {
  sourceDeviceId: number;
  targetDeviceId: number;
  employees: DeviceUser[];
}): Promise<ActionDataResult<QueueAdmsTransferResponse>> {
  try {
    return { ok: true, data: await queueAdmsTemplateTransfer(input) };
  } catch (error) {
    return toActionError(error);
  }
}

export async function getAdmsTransferBatchAction(
  batchId: string,
): Promise<ActionDataResult<AdmsBatchStatusResponse>> {
  try {
    return { ok: true, data: await getAdmsTransferBatch(batchId) };
  } catch (error) {
    return toActionError(error);
  }
}
