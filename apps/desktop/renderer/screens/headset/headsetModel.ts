// Pure logic of the Headset screen: what to show, and how to word it.
import type { OpOutput } from "@quest3hud/core/ops/registry";
import type { LinkStatus } from "../../data/linkModel";

export type LinkInfo = OpOutput<"link.status">;
export type PairStatus = OpOutput<"pair.status">;

export type LinkView =
  | { kind: "unpaired"; problem: string | null }
  | { kind: "paired"; name: string; connected: boolean; reason: string | null };

const OFFLINE =
  "Check that the headset is on, the HUD is running and both are on the same Wi-Fi network.";

/**
 * `live` is the pushed status the sidebar shows. It wins over `link`, which may be cached from
 * before a refresh that failed.
 */
export function viewOfLink(link: LinkInfo, live: LinkStatus = { state: "unknown" }): LinkView {
  const problem = link.problem ?? null;
  const headset = live.state === "unknown" ? link.headset && { name: link.headset.name, connected: link.connected }
    : live.state === "unpaired" ? null
    : { name: live.deviceName, connected: live.state === "connected" };
  if (!headset) return { kind: "unpaired", problem };
  const { name, connected } = headset;
  // A problem stops new connections, so it is worth showing even while connected.
  return { kind: "paired", name, connected, reason: problem ?? (connected ? null : OFFLINE) };
}

export type OfferPhase = "open" | "locked" | "expired" | "paired" | "ended";

/**
 * Where our offer stands. `pair.status` may still hold an answer about an earlier offer, so only
 * one with our expiry counts; `seen` says that such an answer has arrived before, after which a
 * different one means the offer was cancelled or replaced elsewhere.
 */
export function offerPhase(
  expiresAtMs: number,
  status: PairStatus | undefined,
  nowMs: number,
  seen: boolean,
): OfferPhase {
  const ours = status?.expiresAtMs === expiresAtMs ? status.offer : null;
  if (ours === "used") return "paired";
  if (ours === "expired" || nowMs >= expiresAtMs) return "expired";
  if (ours === null) return seen ? "ended" : "open";
  return ours === "locked" ? "locked" : "open";
}

/** `4:05`, never below `0:00`. */
export function formatCountdown(expiresAtMs: number, nowMs: number): string {
  const seconds = Math.max(0, Math.ceil((expiresAtMs - nowMs) / 1000));
  return `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, "0")}`;
}

/** How long ago, in the largest whole unit. */
export function relativeTime(thenMs: number, nowMs: number): string {
  const seconds = Math.floor(Math.max(0, nowMs - thenMs) / 1000);
  if (seconds < 10) return "just now";
  const ago = (count: number, unit: string) => `${count} ${unit}${count === 1 ? "" : "s"} ago`;
  if (seconds < 60) return ago(seconds, "second");
  if (seconds < 3600) return ago(Math.floor(seconds / 60), "minute");
  if (seconds < 86_400) return ago(Math.floor(seconds / 3600), "hour");
  return ago(Math.floor(seconds / 86_400), "day");
}

/** The time is kept with the device record, so none means it has not synced yet. */
export const lastSyncText = (thenMs: number | null, nowMs: number): string =>
  thenMs === null ? "not yet" : relativeTime(thenMs, nowMs);

/** Names of the items the PC knows, by id. */
export interface DocumentNames {
  profiles?: readonly { id: string; name: string }[];
  lists?: readonly { id: string; name: string }[];
  scans?: readonly { id: string; title: string }[];
}

const SINGLE: Record<string, string> = { timer: "Timer", weather: "Weather", prefs: "Preferences" };

/** `notes/bench` becomes `Note list "Bench"`; an item the PC no longer has keeps its id. */
export function documentName(id: string, names: DocumentNames): string {
  const single = SINGLE[id];
  if (single) return single;
  const slash = id.indexOf("/");
  const kind = id.slice(0, slash);
  const key = id.slice(slash + 1).toLowerCase(); // ids compare ignoring case
  const same = (item: { id: string }) => item.id.toLowerCase() === key;
  const named = (label: string, name: string | undefined) =>
    name ? `${label} "${name}"` : `${label} (${id.slice(slash + 1)})`;
  if (kind === "profile") return named("Profile", names.profiles?.find(same)?.name);
  if (kind === "notes") return named("Note list", names.lists?.find(same)?.name);
  if (kind === "scan") return named("Scan", names.scans?.find(same)?.title);
  return id;
}

/** The protocol's reject codes (7.5) in plain words. */
const REASONS: Record<string, string> = {
  invalid: "The headset could not read it.",
  limit: "Something in it is too long, or there are too many items.",
  "id-mismatch": "Its id does not match its contents.",
  conflict: "The headset has a profile whose id differs only in capital letters.",
  "unknown-kind": "The headset's version of the HUD does not know this kind of data.",
  "too-large": "It is too large to send.",
  "storage-failed": "The headset could not save it.",
};

export const rejectionReason = (code: string): string => REASONS[code] ?? "The headset did not accept it.";

/** A whole number from 1 to 65535, else null. */
export function parsePort(text: string): number | null {
  if (!/^\d{1,5}$/.test(text.trim())) return null;
  const port = Number(text);
  return port >= 1 && port <= 65535 ? port : null;
}
