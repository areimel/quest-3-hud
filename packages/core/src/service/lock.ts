// Private folders, the single-host lock and the host file.
import { chmodSync, lstatSync, mkdirSync, readFileSync, renameSync, writeFileSync } from "node:fs";
import { DatabaseSync } from "node:sqlite";

import { OpError } from "../ops/errors.ts";

/**
 * False when the folder does not exist. Throws when another user owns it or may enter it: a
 * socket found there could be anyone's, and keys are sent over it.
 */
export function isPrivateDir(dir: string): boolean {
  const stats = lstatSync(dir, { throwIfNoEntry: false });
  if (!stats) return false;
  const mine = stats.uid === process.getuid?.();
  if (!stats.isDirectory() || !mine || (stats.mode & 0o077) !== 0) {
    throw new OpError("unauthorized", `${dir} must be a folder only you can open (mode 700).`);
  }
  return true;
}

export function ensurePrivateDir(dir: string): void {
  mkdirSync(dir, { recursive: true, mode: 0o700 });
  const stats = lstatSync(dir);
  if (stats.isDirectory() && stats.uid === process.getuid?.()) chmodSync(dir, 0o700);
  isPrivateDir(dir);
}

/**
 * Takes the lock, or returns null when another host has it. It is SQLite's file lock, which the
 * system drops when the process dies, so there is no stale lock to clean up. Returns the release.
 */
export function acquireLock(file: string): (() => void) | null {
  const db = new DatabaseSync(file);
  try {
    db.exec("PRAGMA locking_mode = EXCLUSIVE");
    db.exec("BEGIN EXCLUSIVE");
  } catch (error) {
    db.close();
    const code = (error as { errcode?: number }).errcode ?? 0;
    // SQLITE_BUSY
    if ((code & 0xff) === 5) return null;
    throw error;
  }
  return () => db.close();
}

export function writeHostFile(file: string, socket: string): void {
  const partial = `${file}.${process.pid}`;
  writeFileSync(partial, JSON.stringify({ socket, pid: process.pid }), { mode: 0o600 });
  renameSync(partial, file);
}

/** The socket the last host recorded, if any. */
export function readHostFile(file: string): string | null {
  try {
    const value = JSON.parse(readFileSync(file, "utf8")) as { socket?: unknown } | null;
    return typeof value?.socket === "string" ? value.socket : null;
  } catch {
    return null;
  }
}
