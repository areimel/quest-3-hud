// Opens the database file: creates it, quarantines a damaged one, opens a newer one read-only. Uses fs, never electron.
import { DatabaseSync } from "node:sqlite";
import { existsSync, renameSync } from "node:fs";
import { MIGRATIONS, type Migration } from "../migrations";
import { configure, migrate, userVersion } from "./dbCore";

export interface OpenOptions { now(): number; warn(msg: string): void; migrations?: readonly Migration[] }

const SUFFIXES = ["", "-wal", "-shm"] as const;

function moveAside(path: string, tag: string, now: number): void {
  for (const suffix of SUFFIXES) {
    const from = path + suffix;
    if (existsSync(from)) renameSync(from, `${path}.${tag}-${now}${suffix}`);
  }
}

/** The rename used by reset for a newer file: `<path>.newer-<now>` (and its -wal and -shm files). */
export function moveAsideNewer(path: string, now: number): void {
  moveAside(path, "newer", now);
}

/** SQLITE_CORRUPT (11) and SQLITE_NOTADB (26): the file is not a usable database. */
function isDamage(e: unknown): boolean {
  const code = (e as { errcode?: number } | null)?.errcode;
  return code === 11 || code === 26;
}

function openChecked(path: string, migrations: readonly Migration[]): { db: DatabaseSync; newer: boolean } {
  let db = new DatabaseSync(path);
  try {
    // user_version first: reading it touches nothing, so a newer file is never configured or migrated.
    if (userVersion(db) > (migrations.at(-1)?.version ?? 0)) {
      db.close();
      db = new DatabaseSync(path, { readOnly: true });
      db.exec("PRAGMA foreign_keys = ON");
      return { db, newer: true };
    }
    configure(db);
    const check = db.prepare("PRAGMA quick_check").all() as { quick_check: string }[];
    if (check.length !== 1 || check[0].quick_check !== "ok") throw Object.assign(new Error("quick_check failed"), { errcode: 11 });
    return { db, newer: migrate(db, migrations).newer };
  } catch (e) {
    try { db.close(); } catch { /* already closed */ }
    throw e;
  }
}

export function openStore(path: string, opts: OpenOptions): { db: DatabaseSync; newer: boolean } {
  const migrations = opts.migrations ?? MIGRATIONS;
  try {
    return openChecked(path, migrations);
  } catch (e) {
    if (!isDamage(e)) throw e;
    const now = opts.now();
    moveAside(path, "unreadable", now);
    opts.warn(`The database was unreadable and was moved aside (${(e as Error).message}); starting empty.`);
    return openChecked(path, migrations);
  }
}
