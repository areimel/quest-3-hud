// The rules of a phone link that both of its ends follow (docs/companion/protocol.md, 12.2 and 12.3),
// for the simulated headset and the tests. Pure, no I/O.
import { protocol } from "../contract.ts";
import { documentKind } from "../ids.ts";

/** Whether a server with these `welcome.docKinds` holds a document; no list means it holds all. */
export function servesDocument(docKinds: readonly string[] | undefined, id: string): boolean {
  if (docKinds === undefined) return true;
  const kind = documentKind(id);
  return kind !== null && docKinds.includes(kind);
}

export interface PhoneClock {
  /** The phone's link time minus its own clock. */
  offsetMs: number;
  /** Whether the ping before, on this connection, had `linkMs`. A connection starts with false. */
  hadLinkMs: boolean;
}

/** The phone's clock state after one ping; `nowMs` is the phone's own clock. */
export function nextPhoneOffset(state: PhoneClock, ping: { nowMs: number; linkMs?: number | undefined }): PhoneClock {
  // No link time from the headset: the phone's clock is the link's.
  if (ping.linkMs === undefined) return { offsetMs: 0, hadLinkMs: false };
  const sample = ping.linkMs - ping.nowMs;
  const adopt = !state.hadLinkMs || Math.abs(sample - state.offsetMs) > protocol.clockOffsetDeadbandMs;
  return { offsetMs: adopt ? sample : state.offsetMs, hadLinkMs: true };
}
