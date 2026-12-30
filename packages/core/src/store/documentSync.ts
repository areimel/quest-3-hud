// What the sync engine needs from the document store: the manifest, the documents to send, and
// applying received ones with their revisions as they came (protocol 6 and 7).
import { parseDocument } from "@quest3hud/schema/documents/kinds";
import type { Scan } from "@quest3hud/schema/documents/scan";
import { compareApplyOrder, compareSendOrder, parseDocumentId } from "@quest3hud/schema/ids";
import type { RejectCode } from "@quest3hud/schema/contract";
import {
  PC_UNTOUCHED_REVISION,
  classifyIncoming,
  compareRevisions,
  nextRevision,
  repairedRevision,
  tombstonesToDrop,
} from "@quest3hud/schema/link/revisions";
import type { Manifest, Revision } from "@quest3hud/schema/link/revisions";
import type { ChangeEvent, DocumentId } from "../ops/context.ts";
import type { Database } from "./db.ts";
import { allEntries, dropEntries, liveEntries, readEntry, writeEntry } from "./documentRows.ts";
import type { Entry } from "./documentRows.ts";
import { clashesInCase, isShippedProfile } from "./documentRules.ts";
import type { DocumentStoreOptions } from "./documents.ts";

/** A document of a `sync.docs` message: a body, or `deleted`. */
export interface WireDocument {
  id: string;
  rev: Revision;
  body?: unknown;
  deleted?: boolean;
}

/**
 * `kept`: a delete the PC cannot carry out. The local copy got a newer revision, which a
 * "local" change event announces so that it is sent back.
 */
export type ApplyResult = { id: string; rev: Revision } & (
  | { outcome: "applied" | "ignored" | "kept" }
  | { outcome: "rejected"; code: RejectCode; message: string }
);

export interface SyncMethods {
  /**
   * Every document and tombstone to tell the peer about; forgets old tombstones first. Given the
   * peer's manifest, revisions the peer would refuse as too far ahead are first replaced (6.5).
   */
  manifest(peer?: Manifest): Promise<Manifest>;
  /** The documents to send for these ids, in sending order. Unknown ids are left out. */
  readForSend(ids: readonly string[]): Promise<WireDocument[]>;
  /** Applies a received message. One result per document, in applying order. */
  applyRemote(docs: readonly WireDocument[]): Promise<ApplyResult[]>;
  /** After the first complete sync (6.3): removes the PC's untouched note lists. */
  dropPlaceholderNoteLists(): Promise<DocumentId[]>;
}

/**
 * A scan's picture never changes once known (5.7), so an edit that lacks it keeps the stored
 * one. Without it the picture would never be asked for or served again.
 */
function keepPicture(incoming: string, stored: string): string {
  const next = JSON.parse(incoming) as Partial<Scan>;
  const { picture } = JSON.parse(stored) as Partial<Scan>;
  return next.picture || !picture ? incoming : JSON.stringify({ ...next, picture });
}

const isPlaceholder = (entry: Entry): boolean =>
  compareRevisions(entry.rev, PC_UNTOUCHED_REVISION) === 0;

export function createSyncMethods(
  database: Database,
  options: DocumentStoreOptions,
  publish: (event: ChangeEvent, deleted: readonly DocumentId[]) => Promise<void>,
): SyncMethods {
  const { orm } = database;

  async function isLastNoteList(id: string): Promise<boolean> {
    const lists = await liveEntries(orm, "notes");
    return lists.length === 1 && lists[0]?.id === id;
  }

  async function applyOne(doc: WireDocument): Promise<ApplyResult> {
    const { id, rev } = doc;
    const reject = (code: RejectCode, message: string): ApplyResult => ({
      id,
      rev,
      outcome: "rejected",
      code,
      message,
    });

    let body: string | null = null;
    if (doc.deleted !== true) {
      const parsed = parseDocument(id, doc.body);
      if (!parsed.ok) return reject(parsed.code, parsed.message);
      if (await clashesInCase(orm, id)) return reject("conflict", "id: differs only in case");
      body = JSON.stringify(parsed.body);
    } else if (!parseDocumentId(id)) {
      return reject("unknown-kind", "unknown document id");
    }

    const key = id as DocumentId;
    const local = await readEntry(orm, id);
    const now = options.now();
    const decision = classifyIncoming(
      local && { rev: local.rev, deleted: local.body === null },
      { id, rev, deleted: body === null },
      now,
    );
    if (decision === "invalid") return reject("invalid", "revision or delete not allowed");
    if (decision === "ignore") return { id, rev, outcome: "ignored" };

    if (body === null && (isShippedProfile(key) || (await isLastNoteList(id)))) {
      // An untouched shipped profile is no document, so there is nothing to send back.
      if (!local || local.body === null) return { id, rev, outcome: "ignored" };
      const newer = nextRevision(now, options.deviceId, rev);
      await writeEntry(orm, { id: key, rev: newer, body: local.body }, now);
      return { id, rev: newer, outcome: "kept" };
    }
    if (body !== null && local?.body && parseDocumentId(id)?.kind === "scan") {
      body = keepPicture(body, local.body);
    }
    await writeEntry(orm, { id: key, rev: { t: rev.t, d: rev.d }, body }, now);
    return { id, rev, outcome: "applied" };
  }

  return {
    manifest: (peer) =>
      database.transaction(async () => {
        const now = options.now();
        const manifest: Manifest = {};
        for (const entry of await allEntries(orm)) {
          if (isPlaceholder(entry)) continue;
          const theirs = peer && Object.hasOwn(peer, entry.id) ? peer[entry.id]?.revision : null;
          const repaired = peer && repairedRevision(entry.rev, theirs, now, options.deviceId);
          if (repaired) await writeEntry(orm, { ...entry, rev: repaired }, now);
          manifest[entry.id] = { revision: repaired ?? entry.rev, deleted: entry.body === null };
        }
        const expired = tombstonesToDrop(manifest, now);
        await dropEntries(orm, expired);
        for (const id of expired) delete manifest[id];
        return manifest;
      }),

    readForSend: (ids) =>
      database.run(async () => {
        const found: WireDocument[] = [];
        for (const id of new Set(ids)) {
          const entry = await readEntry(orm, id);
          if (!entry || isPlaceholder(entry)) continue;
          found.push(
            entry.body === null
              ? { id, rev: entry.rev, deleted: true }
              : { id, rev: entry.rev, body: JSON.parse(entry.body) as unknown },
          );
        }
        return found.sort(compareSendOrder);
      }),

    async applyRemote(docs) {
      const { results, deleted } = await database.transaction(async () => {
        const done: ApplyResult[] = [];
        for (const doc of [...docs].sort(compareApplyOrder)) {
          try {
            done.push(await applyOne(doc));
          } catch {
            const failed = { code: "storage-failed", message: "could not be saved" } as const;
            done.push({ id: doc.id, rev: doc.rev, outcome: "rejected", ...failed });
          }
        }
        // By what is stored now: a tombstone in the input may have been ignored as older.
        const gone: DocumentId[] = [];
        for (const { id, outcome } of done) {
          if (outcome !== "applied") continue;
          if ((await readEntry(orm, id))?.body === null) gone.push(id as DocumentId);
        }
        return { results: done, deleted: gone };
      });
      const idsOf = (outcome: ApplyResult["outcome"]) =>
        results.filter((r) => r.outcome === outcome).map((r) => r.id as DocumentId);
      await publish({ ids: idsOf("applied"), origin: "remote" }, deleted);
      await publish({ ids: idsOf("kept"), origin: "local" }, []);
      return results;
    },

    async dropPlaceholderNoteLists() {
      const ids = await database.transaction(async () => {
        const lists = await liveEntries(orm, "notes");
        // Never leave the PC without a list.
        if (lists.every(isPlaceholder)) return [];
        const untouched = lists.filter(isPlaceholder).map((entry) => entry.id);
        await dropEntries(orm, untouched);
        return untouched;
      });
      // "remote", so that nothing is sent for them; screens still refresh.
      await publish({ ids, origin: "remote" }, []);
      return ids;
    },
  };
}
