// Document ids (protocol 5.1), the order of documents in a batch (7.3, 7.4) and device ids.
import { DOCUMENT_KINDS, limits, protocol } from "./contract.ts";
import type { DocumentKind, PeerKind } from "./contract.ts";
import { equalsIgnoreCase, lowerInvariant, unique } from "./text.ts";

/** Kinds with one document each, whose id is the kind itself. */
export type SingletonKind = "timer" | "weather" | "prefs";
/** Kinds whose ids are `<kind>/<key>`. */
export type KeyedKind = Exclude<DocumentKind, SingletonKind>;

export type ParsedDocumentId =
  | { kind: KeyedKind; key: string }
  | { kind: SingletonKind; key: null };

export const TIMER_DOC_ID = "timer";
export const WEATHER_DOC_ID = "weather";
export const PREFS_DOC_ID = "prefs";

const SAFE_ID = new RegExp(limits.profile.idPattern);
const DOCUMENT_ID = new RegExp(protocol.documentIdPattern);
const DEVICE_ID = new RegExp(protocol.deviceIdPattern);

/** Whether a string may be a profile, note list or scan id (`ProfileStore.IsSafeId`). */
export function isSafeId(id: string): boolean {
  return SAFE_ID.test(id);
}

function keyedId(kind: KeyedKind, key: string): string {
  if (!isSafeId(key)) throw new Error(`Not a usable ${kind} id.`);
  return `${kind}/${key}`;
}

export const profileDocId = (profileId: string): string => keyedId("profile", profileId);
export const noteListDocId = (listId: string): string => keyedId("notes", listId);
export const scanDocId = (scanId: string): string => keyedId("scan", scanId);

export function parseDocumentId(id: string): ParsedDocumentId | null {
  if (!DOCUMENT_ID.test(id)) return null;
  const slash = id.indexOf("/");
  if (slash < 0) return { kind: id as SingletonKind, key: null };
  return { kind: id.slice(0, slash) as KeyedKind, key: id.slice(slash + 1) };
}

export function documentKind(id: string): DocumentKind | null {
  return parseDocumentId(id)?.kind ?? null;
}

/** Document ids compare ignoring case. */
export function sameDocumentId(a: string, b: string): boolean {
  return equalsIgnoreCase(a, b);
}

/** Timer, weather and prefs have no tombstones; a delete of one is rejected as `invalid`. */
export function isDeletableKind(kind: DocumentKind): boolean {
  return kind === "profile" || kind === "notes" || kind === "scan";
}

/** A document of a `sync.docs` message, or anything else with its id and tombstone flag. */
export interface BatchEntry {
  id: string;
  deleted?: boolean | undefined;
}

function kindRank(id: string): number {
  const kind = documentKind(id);
  return kind === null ? DOCUMENT_KINDS.length : DOCUMENT_KINDS.indexOf(kind);
}

const byCodeUnit = (a: string, b: string): number => (a < b ? -1 : a > b ? 1 : 0);

/** Sending order (7.3): live documents before tombstones; within each by kind, then id. */
export function compareSendOrder(a: BatchEntry, b: BatchEntry): number {
  return (
    Number(a.deleted === true) - Number(b.deleted === true) ||
    kindRank(a.id) - kindRank(b.id) ||
    byCodeUnit(a.id, b.id)
  );
}

/** Applying order (7.4): by kind, upserts before tombstones within a kind, then id. */
export function compareApplyOrder(a: BatchEntry, b: BatchEntry): number {
  return (
    kindRank(a.id) - kindRank(b.id) ||
    Number(a.deleted === true) - Number(b.deleted === true) ||
    byCodeUnit(a.id, b.id)
  );
}

/** The id for a new profile (`ProfileStore.UniqueId`): one "-" per unit outside a-z and 0-9. */
export function newProfileId(name: string, takenIds: Iterable<string>): string {
  const dashed = lowerInvariant(name).replace(/[^a-z0-9]/g, "-").replace(/^-+|-+$/g, "");
  const stem = (dashed || "profile").slice(0, limits.profile.idStemMaxLength);
  const taken = Array.from(takenIds);
  return unique(stem, "-", Number.MAX_SAFE_INTEGER, (candidate) =>
    taken.some((id) => equalsIgnoreCase(id, candidate)),
  );
}

export type DevicePrefix = "hs" | "pc" | "ph";

/** The id prefix of a server of this kind. */
export function peerPrefix(kind: PeerKind): DevicePrefix {
  return kind === "phone" ? "ph" : "pc";
}

export function isDeviceId(value: string, prefix?: DevicePrefix): boolean {
  return DEVICE_ID.test(value) && (prefix === undefined || value.startsWith(`${prefix}_`));
}

/** A fresh random id; make one once per installation and keep it. */
export function newDeviceId(prefix: DevicePrefix): string {
  const bytes = globalThis.crypto.getRandomValues(new Uint8Array(8));
  return `${prefix}_${Array.from(bytes, (byte) => byte.toString(16).padStart(2, "0")).join("")}`;
}
