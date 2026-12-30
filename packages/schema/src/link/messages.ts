// Wire messages of the headset-PC link (docs/companion/protocol.md, sections 4, 7 and 9).
// Schemas and JSON helpers only: no I/O and no Node-only imports, because the renderer may import this file.
// Unknown fields are stripped, so a newer peer's extra fields do not break an older one (section 1).
import { z } from "zod";
import {
  CLOSE_CODES, ERROR_CODES, HANDSHAKE_MODES, REJECT_CODES, limits, protocol,
} from "../contract.ts";
import type { ErrorCode } from "../contract.ts";
import { isDeviceId } from "../ids.ts";
import { safeIdSchema } from "../documents/shared.ts";
import { foldCase } from "../text.ts";
import { isValidRevision } from "./revisions.ts";

const SHA256_BYTES = 32; // HMAC-SHA256 proofs (4.3)

/** Unpadded base64url of exactly `bytes` bytes (section 1, binary values). */
function base64urlOf(bytes: number) {
  const length = Math.ceil((bytes * 4) / 3);
  return z.string().regex(new RegExp(`^[A-Za-z0-9_-]{${length}}$`), "not base64url of the stated length");
}

/** Dotted IPv4 with plain decimal octets, no leading zeros (section 11). */
const IPV4 = /^(25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)(\.(25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)){3}$/;

const protocolNumber = z.int().min(1);
const timeMs = z.int().min(0);
const port = z.int().min(1).max(65535);
const seq = z.int().min(1);
const displayText = z.string().max(limits.deviceNameMaxLength);
const nonce = base64urlOf(protocol.nonceBytes);
const proof = base64urlOf(SHA256_BYTES);
const codeSalt = base64urlOf(protocol.codeSaltBytes);

/** Link time and device (section 6.1). The PC placeholder `d: ""` is never on the wire. */
export const revisionSchema = z
  .object({ t: z.int(), d: z.string() })
  .refine(isValidRevision, "not a revision: time out of range or bad device id");

/** A manifest's `docs` object: document id -> revision. Tombstones are listed like the rest (section 9, 7). */
export const manifestDocsSchema = z.record(z.string(), revisionSchema);

/** One entry of `sync.docs`: exactly one of `body` or `deleted: true` (section 9, 8). `body` stays unknown here. */
export const syncDocSchema = z
  .object({
    id: z.string(),
    rev: revisionSchema,
    body: z.unknown().optional(),
    deleted: z.boolean().optional(),
  })
  .refine(
    (doc) => (doc.body !== undefined && doc.body !== null) !== (doc.deleted === true),
    "needs exactly one of body or deleted: true",
  );

/** One entry of `sync.reject` (section 9, 7.5). */
export const syncRejectDocSchema = z.object({
  id: z.string(),
  rev: revisionSchema,
  code: z.enum(REJECT_CODES),
  message: z.string().max(protocol.maxRejectMessageLength),
});

export const helloSchema = z.object({
  type: z.literal("hello"),
  protocolMin: protocolNumber,
  protocolMax: protocolNumber,
  mode: z.enum(HANDSHAKE_MODES),
  deviceId: z.string().refine((id) => isDeviceId(id, "hs"), "not a headset device id"),
  deviceName: displayText,
  appVersion: displayText,
  nonce,
});

export const challengeSchema = z.object({
  type: z.literal("challenge"),
  protocol: protocolNumber,
  pcId: z.string().refine((id) => isDeviceId(id, "pc"), "not a PC device id"),
  pcName: z.string(),
  nonce,
  /** Present only in pair-code; the challenge does not name the mode, so the headset checks it. */
  codeSalt: codeSalt.optional(),
});

export const authSchema = z.object({
  type: z.literal("auth"),
  proof,
});

export const welcomeSchema = z.object({
  type: z.literal("welcome"),
  proof,
  addresses: z.array(z.string().regex(IPV4, "not an IPv4 address")).min(1).max(limits.maxPcAddresses),
  port,
  appVersion: z.string(),
});

export const pingSchema = z.object({
  type: z.literal("ping"),
  sentMs: timeMs,
});

export const pongSchema = z.object({
  type: z.literal("pong"),
  sentMs: timeMs,
  pcMs: timeMs,
});

export const syncManifestSchema = z.object({
  type: z.literal("sync.manifest"),
  docs: manifestDocsSchema,
});

export const syncDocsSchema = z.object({
  type: z.literal("sync.docs"),
  seq,
  docs: z
    .array(syncDocSchema)
    .max(protocol.maxDocumentsPerMessage)
    // Ids compare ignoring case (5.1).
    .refine((docs) => new Set(docs.map((doc) => foldCase(doc.id))).size === docs.length, "a repeated document id"),
});

export const syncDoneSchema = z.object({
  type: z.literal("sync.done"),
  count: z.int().min(0),
});

export const syncRejectSchema = z.object({
  type: z.literal("sync.reject"),
  seq,
  docs: z.array(syncRejectDocSchema),
});

export const syncAckSchema = z.object({
  type: z.literal("sync.ack"),
  seq,
});

export const picturesWantSchema = z.object({
  type: z.literal("pictures.want"),
  ids: z.array(safeIdSchema).max(protocol.maxWantedPictures),
});

export const unpairSchema = z.object({
  type: z.literal("unpair"),
});

export const errorSchema = z.object({
  type: z.literal("error"),
  code: z.enum(ERROR_CODES),
  message: z.string(),
  /** Only with bad-proof in pair-code. */
  attemptsLeft: z.int().min(0).optional(),
  /** Only with version-unsupported. */
  protocolMin: protocolNumber.optional(),
  protocolMax: protocolNumber.optional(),
});

/** Every message of section 9, discriminated by `type`. */
export const linkMessageSchema = z.discriminatedUnion("type", [
  helloSchema,
  challengeSchema,
  authSchema,
  welcomeSchema,
  pingSchema,
  pongSchema,
  syncManifestSchema,
  syncDocsSchema,
  syncDoneSchema,
  syncRejectSchema,
  syncAckSchema,
  picturesWantSchema,
  unpairSchema,
  errorSchema,
]);

export type LinkMessage = z.infer<typeof linkMessageSchema>;
export type HelloMessage = z.infer<typeof helloSchema>;
export type ChallengeMessage = z.infer<typeof challengeSchema>;
export type AuthMessage = z.infer<typeof authSchema>;
export type WelcomeMessage = z.infer<typeof welcomeSchema>;
export type PingMessage = z.infer<typeof pingSchema>;
export type PongMessage = z.infer<typeof pongSchema>;
export type SyncManifestMessage = z.infer<typeof syncManifestSchema>;
export type SyncDocsMessage = z.infer<typeof syncDocsSchema>;
export type SyncDoneMessage = z.infer<typeof syncDoneSchema>;
export type SyncRejectMessage = z.infer<typeof syncRejectSchema>;
export type SyncAckMessage = z.infer<typeof syncAckSchema>;
export type PicturesWantMessage = z.infer<typeof picturesWantSchema>;
export type UnpairMessage = z.infer<typeof unpairSchema>;
export type ErrorMessage = z.infer<typeof errorSchema>;
export type SyncDocEntry = z.infer<typeof syncDocSchema>;

/** Close code the socket ends with after each `error` message (section 4.5). */
export const ERROR_CLOSE_CODES: Record<ErrorCode, number> = {
  "bad-message": CLOSE_CODES.badMessage,
  "version-unsupported": CLOSE_CODES.versionUnsupported,
  "pairing-closed": CLOSE_CODES.authFailed,
  "code-locked": CLOSE_CODES.authFailed,
  "bad-proof": CLOSE_CODES.authFailed,
  "unknown-device": CLOSE_CODES.authFailed,
  timeout: CLOSE_CODES.timeout,
  "too-large": CLOSE_CODES.tooLarge,
  internal: CLOSE_CODES.internal,
};

export type LinkParseResult = { ok: true; message: LinkMessage } | { ok: false; code: ErrorCode };

/** UTF-8 length in bytes, using TextEncoder so that it works in the browser too. */
export function utf8ByteLength(text: string): number {
  return new TextEncoder().encode(text).byteLength;
}

/**
 * Read one WebSocket text message. Over the size limit is `too-large`; invalid JSON, an unknown
 * `type` and any schema failure are `bad-message`. After the handshake an unknown `type` is
 * ignored rather than answered (section 9), so the caller decides what `bad-message` means there.
 */
export function parseLinkMessage(text: string): LinkParseResult {
  if (utf8ByteLength(text) > protocol.maxMessageBytes) return { ok: false, code: "too-large" };
  let json: unknown;
  try {
    json = JSON.parse(text);
  } catch {
    return { ok: false, code: "bad-message" };
  }
  const result = linkMessageSchema.safeParse(json);
  if (!result.success) return { ok: false, code: "bad-message" };
  return { ok: true, message: result.data };
}

/** Validate and write one message as JSON text. Throws on an invalid or oversized message: that is a bug in the sender. */
export function encodeLinkMessage(message: LinkMessage): string {
  const text = JSON.stringify(linkMessageSchema.parse(message));
  if (utf8ByteLength(text) > protocol.maxMessageBytes) {
    throw new RangeError("The link message is over the protocol's size limit.");
  }
  return text;
}
