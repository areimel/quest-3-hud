// Opens the database: migrations, refusal of a newer file, recovery from a damaged one, and the
// one queue through which every access goes.
import { chmodSync, closeSync, existsSync, openSync, renameSync } from "node:fs";
import { DatabaseSync } from "node:sqlite";
import type { SQLInputValue } from "node:sqlite";
import { drizzle } from "drizzle-orm/sqlite-proxy";
import type { SqliteRemoteDatabase } from "drizzle-orm/sqlite-proxy";
import { OpError } from "../ops/errors.ts";
import { MIGRATIONS } from "./migrations.ts";
import type { Migration } from "./migrations.ts";

export type Orm = SqliteRemoteDatabase;

export interface Database {
  /** Only for use inside `run` or `transaction`. */
  orm: Orm;
  /** Where a damaged file was moved to, when this open started a fresh database. */
  movedAside: string | null;
  /**
   * Runs `work` with the connection to itself, so it cannot fall into another's transaction.
   * Not re-entrant: `work` must not call `run` or `transaction`.
   */
  run<T>(work: () => Promise<T>): Promise<T>;
  /** `run` inside BEGIN IMMEDIATE; all of `work` is stored or none of it. */
  transaction<T>(work: () => Promise<T>): Promise<T>;
  close(): Promise<void>;
}

export interface OpenDatabaseOptions {
  now(): number;
  migrations?: readonly Migration[];
}

const MEMORY = ":memory:";
const SQLITE_CORRUPT = 11;
const SQLITE_NOTADB = 26;

function isDamage(error: unknown): boolean {
  const code = (error as { errcode?: number } | null)?.errcode;
  return code !== undefined && [SQLITE_CORRUPT, SQLITE_NOTADB].includes(code & 0xff);
}

function userVersion(sqlite: DatabaseSync): number {
  return (sqlite.prepare("PRAGMA user_version").get() as { user_version: number }).user_version;
}

function inTransaction(sqlite: DatabaseSync, work: () => void): void {
  sqlite.exec("BEGIN IMMEDIATE");
  try {
    work();
    sqlite.exec("COMMIT");
  } catch (error) {
    sqlite.exec("ROLLBACK");
    throw error;
  }
}

/** Makes the file owner-only before SQLite opens it, so its journal files are created owner-only too. */
function ensurePrivate(path: string): void {
  if (path === MEMORY) return;
  closeSync(openSync(path, "a", 0o600));
  for (const suffix of ["", "-wal", "-shm", "-journal"]) {
    if (existsSync(path + suffix)) chmodSync(path + suffix, 0o600);
  }
}

function prepare(path: string, migrations: readonly Migration[]): DatabaseSync {
  ensurePrivate(path);
  const sqlite = new DatabaseSync(path);
  try {
    // Read before anything is written, so a newer file is left as it is.
    const current = userVersion(sqlite);
    if (current > (migrations.at(-1)?.version ?? 0)) {
      throw new OpError(
        "unavailable",
        "The data was written by a newer version of this app. Update the app to open it.",
      );
    }
    sqlite.exec("PRAGMA busy_timeout = 5000; PRAGMA journal_mode = WAL; PRAGMA foreign_keys = ON;");
    const check = sqlite.prepare("PRAGMA quick_check").all() as { quick_check: string }[];
    if (check[0]?.quick_check !== "ok") {
      throw Object.assign(new Error("The database failed its check."), { errcode: SQLITE_CORRUPT });
    }
    const pending = migrations.filter((migration) => migration.version > current);
    if (pending.length > 0) {
      inTransaction(sqlite, () => {
        for (const migration of pending) {
          sqlite.exec(migration.sql);
          sqlite.exec(`PRAGMA user_version = ${migration.version}`);
        }
      });
    }
    return sqlite;
  } catch (error) {
    sqlite.close();
    throw error;
  }
}

function moveAside(path: string, now: number): string {
  const target = `${path}.bad-${now}`;
  for (const suffix of ["", "-wal", "-shm"]) {
    if (existsSync(path + suffix)) renameSync(path + suffix, target + suffix);
  }
  return target;
}

function proxy(sqlite: DatabaseSync): Orm {
  return drizzle(async (sql, params, method) => {
    const statement = sqlite.prepare(sql);
    const values = params as SQLInputValue[];
    if (method === "run") {
      statement.run(...values);
      return { rows: [] };
    }
    statement.setReturnArrays(true);
    // For "get" drizzle wants the one row itself, or undefined.
    const rows = method === "get" ? statement.get(...values) : statement.all(...values);
    return { rows: rows as unknown[] };
  });
}

export function openDatabase(path: string, options: OpenDatabaseOptions): Database {
  const migrations = options.migrations ?? MIGRATIONS;
  let movedAside: string | null = null;
  let sqlite: DatabaseSync;
  try {
    sqlite = prepare(path, migrations);
  } catch (error) {
    if (path === MEMORY || !isDamage(error)) throw error;
    movedAside = moveAside(path, options.now());
    sqlite = prepare(path, migrations);
  }

  let queue: Promise<unknown> = Promise.resolve();
  const run = <T>(work: () => Promise<T>): Promise<T> => {
    const result = queue.then(work);
    queue = result.catch(() => {});
    return result;
  };

  return {
    orm: proxy(sqlite),
    movedAside,
    run,
    transaction: (work) =>
      run(async () => {
        sqlite.exec("BEGIN IMMEDIATE");
        try {
          const result = await work();
          sqlite.exec("COMMIT");
          return result;
        } catch (error) {
          sqlite.exec("ROLLBACK");
          throw error;
        }
      }),
    close: () => run(async () => sqlite.close()),
  };
}
