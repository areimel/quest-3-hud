// The describer routes (protocol 2.1 and 2.2): key, size and JSON here, the work in the handlers.
import type { IncomingMessage, ServerResponse } from "node:http";
import { protocol } from "@quest3hud/schema/contract";
import { constantTimeEqual, deriveDescriberKey, sha256 } from "@quest3hud/schema/link/crypto";
import type { DeviceStore } from "../store/devices.ts";
import { readBody, sendError, sendJson } from "./http.ts";
import type { DescriberHandlers, DescriberReply } from "./seams.ts";

async function hasKey(devices: DeviceStore, header: string | undefined): Promise<boolean> {
  const presented = /^Bearer (\S+)$/i.exec(header ?? "")?.[1];
  const device = await devices.get();
  const secret = device && (await devices.revealDeviceSecret(device.deviceId));
  if (!presented || !secret) return false;
  // Hashes, so that the comparison is of equal lengths whatever was sent.
  const expected = deriveDescriberKey(secret);
  return constantTimeEqual(sha256(Buffer.from(presented)), sha256(Buffer.from(expected)));
}

/** Runs a handler until the protocol's deadline or until the headset hangs up. */
async function withDeadline(
  response: ServerResponse,
  deadlineMs: number,
  work: (signal: AbortSignal) => Promise<DescriberReply>,
): Promise<DescriberReply | "late"> {
  const controller = new AbortController();
  const hungUp = () => controller.abort();
  response.once("close", hungUp);
  let timer: NodeJS.Timeout | undefined;
  const late = new Promise<"late">((resolve) => {
    timer = setTimeout(() => {
      resolve("late");
      controller.abort();
    }, deadlineMs);
  });
  try {
    return await Promise.race([work(controller.signal), late]);
  } finally {
    clearTimeout(timer);
    response.off("close", hungUp);
  }
}

export interface DescriberHttpDeps {
  devices: DeviceStore;
  describer: DescriberHandlers;
  deadlineMs?: number | undefined;
}

export async function serveDescriber(
  deps: DescriberHttpDeps,
  route: "models" | "chat",
  request: IncomingMessage,
  response: ServerResponse,
): Promise<void> {
  if (!(await hasKey(deps.devices, request.headers.authorization))) {
    return sendError(response, 401, "unauthorized", "The key was not accepted.");
  }

  let work: (signal: AbortSignal) => Promise<DescriberReply> = () => deps.describer.handleModels();
  if (route === "chat") {
    const bytes = await readBody(request, protocol.maxDescriberBodyBytes);
    if (!bytes) return sendError(response, 413, "too-large", "The picture is too large.");
    let body: unknown;
    try {
      body = JSON.parse(bytes.toString("utf8"));
    } catch {
      return sendError(response, 400, "bad-request", "The request was not JSON.");
    }
    work = (signal) => deps.describer.handleChatCompletions(body, signal);
  }

  const reply = await withDeadline(response, deps.deadlineMs ?? protocol.describerDeadlineMs, work);
  if (reply === "late") {
    return sendError(response, 504, "provider-timeout", "The description took too long.");
  }
  if (Buffer.byteLength(JSON.stringify(reply.body)) > protocol.maxDescriberReplyBytes) {
    return sendError(response, 502, "provider-failed", "The description was too long.");
  }
  sendJson(response, reply.status, reply.body);
}
