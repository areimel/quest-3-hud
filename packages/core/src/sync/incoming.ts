// Reading what arrives after the handshake (protocol 4.5, 9, 12.5): an unknown type and a bad
// sensor message are ignored, another known type that does not match its schema is an error.
import type { ErrorCode } from "@quest3hud/schema/contract";
import { isIgnorableMessage, linkMessageSchema, parseLinkMessage } from "@quest3hud/schema/link/messages";
import type { LinkMessage } from "@quest3hud/schema/link/messages";

export type Incoming =
  | { kind: "message"; message: LinkMessage }
  | { kind: "ignore" }
  | { kind: "error"; code: ErrorCode };

const unreadable = (value: unknown): Incoming =>
  isIgnorableMessage(value) ? { kind: "ignore" } : { kind: "error", code: "bad-message" };

/** For a value that is already parsed JSON. */
export function readSessionValue(value: unknown): Incoming {
  const parsed = linkMessageSchema.safeParse(value);
  return parsed.success ? { kind: "message", message: parsed.data } : unreadable(value);
}

/** For the server: one WebSocket text message of an authenticated link. Null is read as absent. */
export function readSessionText(text: string): Incoming {
  const parsed = parseLinkMessage(text);
  if (parsed.ok) return { kind: "message", message: parsed.message };
  if (parsed.code !== "bad-message") return { kind: "error", code: parsed.code };
  try {
    return unreadable(JSON.parse(text));
  } catch {
    return { kind: "error", code: "bad-message" };
  }
}
