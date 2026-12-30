// The SQLite `DocumentStore`: local edits, their revisions and change events. What sync needs
// on top of it is in documentSync.ts.
import { parseDocument } from "@quest3hud/schema/documents/kinds";
import { isDeletableKind, parseDocumentId } from "@quest3hud/schema/ids";
import { nextRevision } from "@quest3hud/schema/link/revisions";
import type {
  ChangeEvent,
  DocumentChange,
  DocumentId,
  DocumentKind,
  DocumentStore,
  StoredDocument,
} from "../ops/context.ts";
import { OpError } from "../ops/errors.ts";
import type { Database } from "./db.ts";
import { liveEntries, readEntry, writeEntry } from "./documentRows.ts";
import type { Entry } from "./documentRows.ts";
import { clashesInCase, isShippedProfile } from "./documentRules.ts";
import { createSyncMethods } from "./documentSync.ts";
import type { SyncMethods } from "./documentSync.ts";

export interface SqliteDocumentStore extends DocumentStore, SyncMethods {}

export interface DocumentStoreOptions {
  deviceId: string;
  now(): number;
  /** Called after a scan's delete is stored. */
  onScanDeleted?(scanId: string): Promise<void>;
}

/** JSON with sorted keys, so that equal bodies are equal text. */
export function canonicalJson(value: unknown): string {
  return JSON.stringify(value, (_key, item: unknown) =>
    item !== null && typeof item === "object" && !Array.isArray(item)
      ? Object.fromEntries(Object.entries(item).sort(([a], [b]) => (a < b ? -1 : a > b ? 1 : 0)))
      : item,
  );
}

function toDocument<B>(entry: Entry | null): StoredDocument<B> | null {
  if (!entry || entry.body === null) return null;
  return { id: entry.id, rev: entry.rev, body: JSON.parse(entry.body) as B };
}

export function createDocumentStore(
  database: Database,
  options: DocumentStoreOptions,
): SqliteDocumentStore {
  const { orm } = database;
  const listeners = new Set<(event: ChangeEvent) => void>();

  async function publish(event: ChangeEvent, deleted: readonly DocumentId[]): Promise<void> {
    for (const id of deleted) {
      if (!id.startsWith("scan/")) continue;
      // The delete is already stored; a picture file left behind must not report it as failed.
      await options.onScanDeleted?.(id.slice("scan/".length)).catch(() => {});
    }
    if (event.ids.length) for (const listener of listeners) listener(event);
  }

  /** The body to store, null for a delete; throws when the change is not allowed. */
  async function bodyOf(change: DocumentChange): Promise<string | null> {
    if ("deleted" in change) {
      const parsed = parseDocumentId(change.id);
      if (!parsed) throw new OpError("invalid", "Unknown document id.");
      if (!isDeletableKind(parsed.kind)) {
        throw new OpError("invalid", `The ${parsed.kind} cannot be deleted.`);
      }
      if (isShippedProfile(change.id)) {
        throw new OpError("refused", "A built-in profile cannot be deleted.");
      }
      return null;
    }
    const parsed = parseDocument(change.id, change.body);
    if (!parsed.ok) throw new OpError("invalid", parsed.message);
    if (await clashesInCase(orm, change.id)) {
      throw new OpError("conflict", "Another profile has this id in different letter case.");
    }
    return canonicalJson(parsed.body);
  }

  async function apply(change: DocumentChange): Promise<boolean> {
    const body = await bodyOf(change);
    const previous = await readEntry(orm, change.id);
    const stored = previous?.body ?? null;
    // Canonical on both sides: a received body keeps the order it was parsed in.
    if ((stored === null ? null : canonicalJson(JSON.parse(stored))) === body) return false;
    const now = options.now();
    const rev = nextRevision(now, options.deviceId, previous?.rev);
    await writeEntry(orm, { id: change.id, rev, body }, now);
    return true;
  }

  return {
    get: <B>(id: DocumentId) =>
      database.run(async () => toDocument<B>(await readEntry(orm, id))),
    list: <B>(kind: DocumentKind) =>
      database.run(async () =>
        (await liveEntries(orm, kind)).flatMap((entry) => toDocument<B>(entry) ?? []),
      ),
    async commit(changes) {
      const changed = await database.transaction(async () => {
        const done: DocumentChange[] = [];
        for (const change of changes) if (await apply(change)) done.push(change);
        return done;
      });
      const ids = changed.map((change) => change.id);
      await publish(
        { ids, origin: "local" },
        changed.filter((change) => "deleted" in change).map((change) => change.id),
      );
      return ids;
    },
    onChange(listener) {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
    ...createSyncMethods(database, options, publish),
  };
}
