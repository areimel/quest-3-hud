// Revisions, manifests and tombstones for the headset link (docs/companion/protocol.md, sections 6 and 7).
// Pure functions only: no I/O and no Node-only imports, because the browser renderer imports this file.

import { DOCUMENT_KINDS, protocol } from "../contract.ts";
import { isDeviceId, parseDocumentId } from "../ids.ts";

/** Link time of an edit (integer Unix ms) and the device that made it. */
export type Revision = { t: number; d: string };

/** What a side holds for one document id. A tombstone keeps its revision. */
export type ManifestEntry = { revision: Revision; deleted: boolean };

/** Document id -> entry, as a side holds it. */
export type Manifest = Record<string, ManifestEntry>;

/** A `sync.manifest` `docs` object: document id -> revision. The wire does not say which entries are tombstones. */
export type WireManifestDocs = Record<string, Revision>;

/** Which ids to send to the peer and which to expect from it, both in protocol order. */
export type SyncPlan = { send: string[]; expect: string[] };

/** Stored state of one document, as the vectors name it. */
export type StoredState = { rev: Revision; deleted: boolean };

/** An incoming document, after the wire fields are read. */
export type IncomingDoc = { id: string; rev: Revision; deleted: boolean };

/** `invalid` means the document must be rejected (sync.reject, 7.5). */
export type Decision = "apply" | "ignore" | "invalid";

export const MAX_REVISION_TIME = protocol.maxRevisionMs; // section 6.1
/** How far ahead of link time, or of the revision already held, an incoming one may be (section 6.5). */
export const MAX_FUTURE_SKEW_MS = protocol.maxFutureSkewMs;
export const TOMBSTONE_TTL_MS = protocol.tombstoneLifetimeMs; // section 6.4
export const TOMBSTONE_LIMIT = protocol.maxTombstones;

/** The PC's placeholder for content it has not touched (section 6.3). Never sent. */
export const PC_UNTOUCHED_REVISION: Revision = { t: 0, d: "" };

const SINGLETON_IDS: readonly string[] = ["timer", "weather", "prefs"];
const KIND_ORDER: readonly string[] = DOCUMENT_KINDS;

/** Code-unit comparison, the same as C# string.CompareOrdinal and JavaScript `<`. */
function ordinal(a: string, b: string): number {
  if (a === b) return 0;
  return a < b ? -1 : 1;
}

/** Order of two revisions (6.1): by t as a number, then by d. Zero means no-op. */
export function compareRevisions(a: Revision, b: Revision): number {
  if (a.t !== b.t) return a.t < b.t ? -1 : 1;
  return ordinal(a.d, b.d);
}

/** Revision for a new edit (6.2). `previous` is the stored revision, a tombstone's included. */
export function nextRevision(now: number, device: string, previous?: Revision | null): Revision {
  const t = previous == null ? now : Math.max(now, previous.t + 1);
  return { t: Math.min(t, MAX_REVISION_TIME), d: device };
}

/**
 * True when a side holding `held` refuses `incoming` (6.5): it is more than 10 minutes ahead of both link
 * time and `held`. A held revision that is itself in the future therefore still accepts the next edit.
 */
export function isTooFarAhead(incoming: Revision, held: Revision | null | undefined, linkNow: number): boolean {
  return incoming.t > Math.max(linkNow, held?.t ?? 0) + MAX_FUTURE_SKEW_MS;
}

/**
 * The revision to store in place of `mine` when the peer, which holds `theirs`, would refuse it (6.5);
 * null when it can stay. Whoever made `mine`, the new one is this device's. Never lowers a revision
 * that the peer holds too or has gone past, and never applies on both sides at once.
 */
export function repairedRevision(
  mine: Revision,
  theirs: Revision | null | undefined,
  linkNow: number,
  device: string,
): Revision | null {
  return isTooFarAhead(mine, theirs, linkNow) ? nextRevision(linkNow, device, theirs) : null;
}

/** Content as the app first creates it: any real edit beats it (6.3). */
export function untouchedRevision(device: string): Revision {
  return { t: 0, d: device };
}

/** First link start on a headset already in use (6.3): defaults stay at t = 0, other content gets linkNow. */
export function firstLinkRevision(isDefault: boolean, linkNow: number, headsetId: string): Revision {
  return { t: isDefault ? 0 : linkNow, d: headsetId };
}

/** Time in range and a device id. Used on incoming documents; the PC placeholder is not valid on the wire. */
export function isValidRevision(r: Revision): boolean {
  return Number.isSafeInteger(r.t) && r.t >= 0 && r.t <= MAX_REVISION_TIME && isDeviceId(r.d);
}

/** The part of an id before the slash; `timer`, `weather` and `prefs` are their own kind. */
export function kindOf(id: string): string {
  const slash = id.indexOf("/");
  return slash < 0 ? id : id.slice(0, slash);
}

/** `timer`, `weather` and `prefs` cannot be deleted (6.4). */
export function isDeletableId(id: string): boolean {
  return !SINGLETON_IDS.includes(id);
}

/**
 * Decide what to do with an incoming document (7.4 step 2 and 6.4).
 * A local document that is absent takes the incoming one, tombstone or not.
 * Tombstones take part in the revision order like any other document; `deleted` never does.
 */
export function classifyIncoming(
  local: StoredState | null | undefined,
  incoming: IncomingDoc,
  nowMs?: number,
): Decision {
  if (parseDocumentId(incoming.id) === null) return "invalid";
  if (incoming.deleted && !isDeletableId(incoming.id)) return "invalid";
  if (!isValidRevision(incoming.rev)) return "invalid";
  if (nowMs !== undefined && isTooFarAhead(incoming.rev, local?.rev, nowMs)) return "invalid";
  if (local == null) return "apply";
  return compareRevisions(incoming.rev, local.rev) > 0 ? "apply" : "ignore";
}

export function shouldApply(local: StoredState | null | undefined, incoming: IncomingDoc, nowMs?: number): boolean {
  return classifyIncoming(local, incoming, nowMs) === "apply";
}

/** True when a tombstone with time `t` is older than 90 days at `nowMs` (kept at exactly 90 days). */
export function isTombstoneExpired(t: number, nowMs: number): boolean {
  return nowMs - t > TOMBSTONE_TTL_MS;
}

/**
 * Tombstones to forget at `nowMs`: expired ones, then the oldest beyond TOMBSTONE_LIMIT (6.4).
 * Live entries are never returned.
 */
export function tombstonesToDrop(manifest: Manifest, nowMs: number): string[] {
  const drop: string[] = [];
  const dead: [string, Revision][] = [];
  for (const [id, entry] of Object.entries(manifest)) {
    if (!entry.deleted) continue;
    if (isTombstoneExpired(entry.revision.t, nowMs)) drop.push(id);
    else dead.push([id, entry.revision]);
  }
  dead.sort((a, b) => compareRevisions(a[1], b[1]) || ordinal(a[0], b[0]));
  const excess = dead.length - TOMBSTONE_LIMIT;
  for (const [id] of dead.slice(0, Math.max(0, excess))) drop.push(id);
  return drop;
}

// Kind rank: unknown kinds go last.
function kindRank(id: string): number {
  const rank = KIND_ORDER.indexOf(kindOf(id));
  return rank < 0 ? KIND_ORDER.length : rank;
}

/** 7.3: live documents before tombstones; then by kind; then by id. */
export function sendCompare(a: { id: string; deleted: boolean }, b: { id: string; deleted: boolean }): number {
  return (Number(a.deleted) - Number(b.deleted)) || (kindRank(a.id) - kindRank(b.id)) || ordinal(a.id, b.id);
}

/** 7.4: by kind; then upserts before tombstones within a kind; then by id. */
export function receiveCompare(a: { id: string; deleted: boolean }, b: { id: string; deleted: boolean }): number {
  return (kindRank(a.id) - kindRank(b.id)) || (Number(a.deleted) - Number(b.deleted)) || ordinal(a.id, b.id);
}

/**
 * 7.1: each side sends what the peer lacks or holds with a lower revision,
 * and expects what it lacks or holds with a lower revision itself.
 * `local` is this side's manifest; `remote` is the peer's, as it came on the wire.
 */
export function diffManifests(local: Manifest, remote: Manifest): SyncPlan {
  const send: { id: string; deleted: boolean }[] = [];
  for (const [id, mine] of Object.entries(local)) {
    const theirs = Object.hasOwn(remote, id) ? remote[id] : undefined;
    if (theirs === undefined || compareRevisions(mine.revision, theirs.revision) > 0) {
      send.push({ id, deleted: mine.deleted });
    }
  }
  const expect: { id: string; deleted: boolean }[] = [];
  for (const [id, theirs] of Object.entries(remote)) {
    const mine = Object.hasOwn(local, id) ? local[id] : undefined;
    if (mine === undefined || compareRevisions(theirs.revision, mine.revision) > 0) {
      expect.push({ id, deleted: theirs.deleted });
    }
  }
  send.sort(sendCompare);
  expect.sort(receiveCompare);
  return { send: send.map((e) => e.id), expect: expect.map((e) => e.id) };
}

/** Manifest to the wire form: names and fields exactly as section 9 shows them. */
export function manifestToWire(manifest: Manifest): WireManifestDocs {
  const docs: WireManifestDocs = {};
  for (const [id, entry] of Object.entries(manifest)) {
    docs[id] = { t: entry.revision.t, d: entry.revision.d };
  }
  return docs;
}

/** Wire form to a manifest. The wire carries no tombstone flag, so every entry has `deleted: false`. */
export function manifestFromWire(docs: WireManifestDocs): Manifest {
  const manifest: Manifest = {};
  for (const [id, rev] of Object.entries(docs)) {
    manifest[id] = { revision: { t: rev.t, d: rev.d }, deleted: false };
  }
  return manifest;
}
