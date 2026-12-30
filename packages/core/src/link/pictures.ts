// Scan pictures over signed HTTP requests (protocol 2.3). The headset is always the client.
import type { IncomingMessage, ServerResponse } from "node:http";
import { protocol } from "@quest3hud/schema/contract";
import type { Scan } from "@quest3hud/schema/documents/scan";
import { isSafeId, scanDocId } from "@quest3hud/schema/ids";
import { deriveHttpKey, sha256 } from "@quest3hud/schema/link/crypto";
import { HTTP_HEADERS, verifyHttpRequest } from "@quest3hud/schema/link/httpSign";
import type { NonceMemory } from "@quest3hud/schema/link/httpSign";
import { withStoreLock } from "../ops/context.ts";
import type { DocumentId, DocumentStore, Logger } from "../ops/context.ts";
import type { DeviceStore } from "../store/devices.ts";
import { readBody, send, sendError } from "./http.ts";
import type { ScanPictureFiles } from "./seams.ts";

export interface PictureHttpDeps {
  devices: DeviceStore;
  documents: DocumentStore;
  pictures: ScanPictureFiles;
  nonces: NonceMemory;
  now(): number;
  log: Logger;
  onPictureStored?: ((scanId: string) => void) | undefined;
}

export async function servePicture(
  deps: PictureHttpDeps,
  scanId: string,
  request: IncomingMessage,
  response: ServerResponse,
): Promise<void> {
  const refuse = (type: "bad-signature" | "clock-skew") =>
    sendError(
      response,
      401,
      type,
      type === "clock-skew" ? "The headset clock is off." : "The request was not accepted.",
    );

  // A stranger is turned away before any of a body is read.
  const paired = await deps.devices.get();
  if (!paired || request.headers[HTTP_HEADERS.device] !== paired.deviceId) {
    return refuse("bad-signature");
  }
  const method = request.method ?? "";
  const body =
    method === "PUT"
      ? await readBody(request, protocol.maxPictureBytes)
      : Buffer.alloc(0);
  if (!body) return sendError(response, 413, "too-large", "The picture is too large.");

  const secret = await deps.devices.revealDeviceSecret(paired.deviceId);
  const verified = verifyHttpRequest({
    method,
    path: request.url ?? "",
    headers: request.headers,
    body,
    nowMs: deps.now(),
    httpKeyFor: (deviceId) =>
      secret && deviceId === paired.deviceId ? deriveHttpKey(secret) : undefined,
    nonces: deps.nonces,
  });
  if (!verified.ok) return refuse(verified.type);

  const notFound = () => sendError(response, 404, "not-found", "No such picture.");
  if (!isSafeId(scanId)) return notFound();
  const liveScan = () => deps.documents.get<Scan>(scanDocId(scanId) as DocumentId);

  if (method === "GET") {
    const picture = (await liveScan()) && (await deps.pictures.read(scanId));
    if (!picture) return notFound();
    return send(response, 200, picture, { "content-type": "image/jpeg" });
  }

  // Under the store lock, as deletes are: the scan cannot go between this check and the write.
  const outcome = await withStoreLock(deps.documents, async () => {
    const document = await liveScan();
    if (!document) return "no-scan";
    if (body[0] !== 0xff || body[1] !== 0xd8 || body[2] !== 0xff) return "not-jpeg";
    const hash = sha256(body).toString("hex");
    const expected = document.body.picture?.sha256;
    if (expected !== undefined && expected !== hash) return "mismatch";
    if ((await deps.pictures.info(scanId))?.sha256 === hash) return "had";
    await deps.pictures.write(scanId, body);
    return "stored";
  });
  if (outcome === "no-scan") return notFound();
  if (outcome === "not-jpeg") {
    return sendError(response, 415, "not-jpeg", "The picture is not a JPEG.");
  }
  if (outcome === "mismatch") {
    return sendError(response, 409, "conflict", "The picture does not match the scan.");
  }
  if (outcome === "stored") {
    deps.log.info("A scan picture arrived", { scanId, bytes: body.length });
    deps.onPictureStored?.(scanId);
  }
  send(response, 204);
}
