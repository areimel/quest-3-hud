// Reading and writing rows of the `documents` table. Call inside `Database.run`/`transaction`.
import { and, eq, inArray } from "drizzle-orm";
import { documentKind } from "@quest3hud/schema/ids";
import type { Revision } from "@quest3hud/schema/link/revisions";
import type { DocumentId } from "../ops/context.ts";
import type { Orm } from "./db.ts";
import { documents } from "./schema.ts";

export interface Entry {
  id: DocumentId;
  rev: Revision;
  /** JSON; null for a tombstone. */
  body: string | null;
}

function toEntry(row: typeof documents.$inferSelect): Entry {
  return {
    id: row.id as DocumentId,
    rev: { t: row.revT, d: row.revD },
    body: row.deleted ? null : row.body,
  };
}

export async function readEntry(orm: Orm, id: string): Promise<Entry | null> {
  const rows = await orm.select().from(documents).where(eq(documents.id, id));
  return rows[0] ? toEntry(rows[0]) : null;
}

export async function liveEntries(orm: Orm, kind: string): Promise<Entry[]> {
  const rows = await orm
    .select()
    .from(documents)
    .where(and(eq(documents.kind, kind), eq(documents.deleted, false)));
  return rows.map(toEntry);
}

export async function allEntries(orm: Orm): Promise<Entry[]> {
  return (await orm.select().from(documents)).map(toEntry);
}

export async function writeEntry(orm: Orm, entry: Entry, now: number): Promise<void> {
  const row = {
    id: entry.id,
    kind: documentKind(entry.id) ?? "",
    body: entry.body,
    revT: entry.rev.t,
    revD: entry.rev.d,
    deleted: entry.body === null,
    updatedMs: now,
  };
  await orm.insert(documents).values(row).onConflictDoUpdate({ target: documents.id, set: row });
}

export async function dropEntries(orm: Orm, ids: readonly string[]): Promise<void> {
  if (ids.length) await orm.delete(documents).where(inArray(documents.id, [...ids]));
}
