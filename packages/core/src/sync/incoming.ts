// Reading what arrives after the handshake (protocol 4.5, 9): an unknown type is ignored, a
// known type that does not match its schema is an error.
import { MESSAGE_TYPES, protocol } from "@quest3hud/schema/contract";
import type { ErrorCode } from "@quest3hud/schema/contract";
import { linkMessageSchema, utf8ByteLength } from "@quest3hud/schema/link/messages";
import type { LinkMessage } from "@quest3hud/schema/link/messages";

export type Incoming =
  | { kind: "message"; message: LinkMessage }
  | { kind: "ignore" }
  | { kind: "error"; code: ErrorCode };

export function readSessionValue(value: unknown): Incoming {
  const parsed = linkMessageSchema.safeParse(value);
  if (parsed.success) return { kind: "message", message: parsed.data };
  const type = (value as { type?: unknown } | null)?.type;
  const unknown = typeof type === "string" && !(MESSAGE_TYPES as readonly string[]).includes(type);
  return unknown ? { kind: "ignore" } : { kind: "error", code: "bad-message" };
}

/** For the server: one WebSocket text message of an authenticated link. */
export function readSessionText(text: string): Incoming {
  if (utf8ByteLength(text) > protocol.maxMessageBytes) return { kind: "error", code: "too-large" };
  let value: unknown;
  try {
    value = JSON.parse(text);
  } catch {
    return { kind: "error", code: "bad-message" };
  }
  return readSessionValue(value);
}
