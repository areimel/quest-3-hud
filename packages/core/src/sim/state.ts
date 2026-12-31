// What the simulated headset holds: documents with revisions and tombstones, scan pictures and
// its clock. Written from docs/companion/protocol.md, sharing no code with the PC's store.
// Bodies are kept in the headset's local time; `wireBody` and `localBody` convert the timer.
import { isDeepStrictEqual } from "node:util";

import { SHIPPED_PROFILE_IDS, isShippedProfileId } from "@quest3hud/schema/contract";
import { defaultDocuments } from "@quest3hud/schema/documents/kinds";
import type { DocumentBody } from "@quest3hud/schema/documents/kinds";
import type { NoteList } from "@quest3hud/schema/documents/notes";
import type { Prefs } from "@quest3hud/schema/documents/prefs";
import type { Profile } from "@quest3hud/schema/documents/profile";
import type { Timer } from "@quest3hud/schema/documents/timer";
import { PREFS_DOC_ID, TIMER_DOC_ID, newDeviceId, parseDocumentId, profileDocId } from "@quest3hud/schema/ids";
import { nextRevision, repairedRevision, tombstonesToDrop, untouchedRevision } from "@quest3hud/schema/link/revisions";
import type { Manifest, Revision } from "@quest3hud/schema/link/revisions";
import { shippedProfiles } from "@quest3hud/schema/shipped";
import { foldCase } from "@quest3hud/schema/text";

export interface Stored {
  id: string;
  rev: Revision;
  deleted: boolean;
  /** Absent on a tombstone. */
  body?: DocumentBody | undefined;
}

export interface StateOptions {
  /** Headset clock minus PC clock. */
  clockSkewMs?: number | undefined;
  /** The PC's clock; the headset's is this plus the skew. */
  now?: (() => number) | undefined;
  deviceId?: string | undefined;
  /** Link time minus this clock, as measured earlier on a paired PC (12.3). */
  pcOffsetMs?: number | undefined;
}

function shiftTimer(timer: Timer, byMs: number): Timer {
  const shift = (value: number) => (value === 0 ? 0 : Math.max(0, value + byMs));
  return { ...timer, anchorUtcMs: shift(timer.anchorUtcMs), alertDueUtcMs: shift(timer.alertDueUtcMs) };
}

export class HeadsetState {
  readonly deviceId: string;
  readonly pictures = new Map<string, Buffer>();
  /** Link time minus headset time, measured over the authority's link (1, 7.2, 12.3). */
  offsetMs = 0;

  readonly #documents = new Map<string, Stored>();
  readonly #shipped = new Map(shippedProfiles().map((p) => [foldCase(profileDocId(p.id)), p]));
  readonly #clock: () => number;
  /** True until the clock has been measured for the first time (6.3, first link start). */
  #neverLinked = true;

  constructor(options: StateOptions = {}) {
    const now = options.now ?? Date.now;
    const skew = options.clockSkewMs ?? 0;
    this.#clock = () => now() + skew;
    this.deviceId = options.deviceId ?? newDeviceId("hs");
    this.offsetMs = options.pcOffsetMs ?? 0;
    for (const { id, body } of defaultDocuments()) {
      this.#documents.set(foldCase(id), { id, rev: untouchedRevision(this.deviceId), deleted: false, body });
    }
  }

  headsetNow(): number {
    return Math.round(this.#clock());
  }

  linkNow(): number {
    return this.headsetNow() + this.offsetMs;
  }

  /** The stored entry, or an untouched shipped profile, which is not a document (5.3). */
  get(id: string): Stored | undefined {
    const stored = this.#documents.get(foldCase(id));
    if (stored) return stored;
    const profile = this.#shipped.get(foldCase(id));
    if (!profile) return undefined;
    return { id: profileDocId(profile.id), rev: untouchedRevision(this.deviceId), deleted: false, body: profile };
  }

  /** The body of a live document. */
  body<Body extends DocumentBody>(id: string): Body | undefined {
    const stored = this.get(id);
    return stored && !stored.deleted ? (stored.body as Body) : undefined;
  }

  /** Every document and tombstone, as copies. */
  entries(): Stored[] {
    return structuredClone([...this.#documents.values()]);
  }

  liveOfKind(kind: "notes" | "scan" | "profile"): Stored[] {
    return [...this.#documents.values()].filter((d) => !d.deleted && parseDocumentId(d.id)?.kind === kind);
  }

  noteLists(): NoteList[] {
    return this.liveOfKind("notes").map((d) => d.body as NoteList);
  }

  /** Shipped profiles in shipped order, then the wearer's own by file name (5.3). */
  profileIds(): string[] {
    const own = this.liveOfKind("profile")
      .map((d) => (d.body as Profile).id)
      .filter((id) => !isShippedProfileId(id))
      .sort((a, b) => (`${a}.json` < `${b}.json` ? -1 : 1));
    return [...SHIPPED_PROFILE_IDS, ...own];
  }

  get prefs(): Prefs {
    return this.body<Prefs>(PREFS_DOC_ID)!;
  }

  /** Stores an arriving document with its revision exactly as received. */
  accept(id: string, rev: Revision, body: DocumentBody | undefined): void {
    const key = foldCase(id);
    const entry: Stored = { id: this.#documents.get(key)?.id ?? id, rev: { ...rev }, deleted: body === undefined };
    if (body !== undefined) entry.body = body;
    else this.#dropPicture(id);
    this.#documents.set(key, entry);
  }

  /**
   * A local edit. False, with nothing changed, if the synced body is the same. An automatic
   * change (a countdown ending) gets `previous.t + 1` only (6.2).
   */
  commit(id: string, body: DocumentBody, automatic = false): boolean {
    const previous = this.get(id);
    if (previous && !previous.deleted && isDeepStrictEqual(previous.body, body)) return false;
    this.accept(id, this.#next(id, automatic ? 0 : this.linkNow()), body);
    return true;
  }

  /** A new revision for content that stays or replaces what arrived (6.4, 5.4). */
  restamp(id: string, after: Revision, body: DocumentBody): void {
    this.accept(id, nextRevision(this.linkNow(), this.deviceId, after), body);
  }

  /** A local delete: a tombstone, and the picture of a scan goes too. */
  remove(id: string): boolean {
    const stored = this.get(id);
    if (!stored || stored.deleted) return false;
    this.accept(id, this.#next(id, this.linkNow()), undefined);
    return true;
  }

  #next(id: string, now: number): Revision {
    // An untouched shipped profile has no revision entry.
    return nextRevision(now, this.deviceId, this.#documents.get(foldCase(id))?.rev);
  }

  #dropPicture(id: string): void {
    const parsed = parseDocumentId(id);
    if (parsed?.kind === "scan") this.pictures.delete(parsed.key);
  }

  /** Call after each clock measurement; the first one stamps what was edited before any link. */
  clockMeasured(offsetMs: number): void {
    this.offsetMs = offsetMs;
    if (!this.#neverLinked) return;
    this.#neverLinked = false;
    const defaults = new Map(defaultDocuments().map(({ id, body }) => [foldCase(id), body]));
    for (const [key, entry] of this.#documents) {
      if (entry.deleted) continue;
      const untouched = isDeepStrictEqual(entry.body, defaults.get(key));
      entry.rev = { t: untouched ? 0 : this.linkNow(), d: this.deviceId };
    }
  }

  /** Replaces the revisions the PC would refuse as too far ahead; content stays (6.5). */
  repairRevisions(theirs: Manifest): void {
    const held = new Map(Object.entries(theirs).map(([id, entry]) => [foldCase(id), entry.revision]));
    const now = this.linkNow();
    for (const [key, entry] of this.#documents) {
      entry.rev = repairedRevision(entry.rev, held.get(key), now, this.deviceId) ?? entry.rev;
    }
  }

  /** Forgets old tombstones first, as a side does when it builds its manifest (11). */
  manifest(): Manifest {
    const manifest: Manifest = {};
    for (const { id, rev, deleted } of this.#documents.values()) manifest[id] = { revision: rev, deleted };
    for (const id of tombstonesToDrop(manifest, this.linkNow())) {
      delete manifest[id];
      this.#documents.delete(foldCase(id));
    }
    return manifest;
  }

  wireBody(id: string, body: DocumentBody): DocumentBody {
    return id === TIMER_DOC_ID ? shiftTimer(body as Timer, this.offsetMs) : body;
  }

  localBody(id: string, body: DocumentBody): DocumentBody {
    return id === TIMER_DOC_ID ? shiftTimer(body as Timer, -this.offsetMs) : body;
  }
}
