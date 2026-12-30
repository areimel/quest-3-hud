// Sample collections that exercise the generic store: the app itself declares none.
import type { CollectionSpec } from "../../shared/collections/base";
import { bool, isObject, isoDate, str } from "../../shared/collections/heal";
import { INITIAL } from "../../electron/store/migrations/001_initial";
import type { Migration } from "../../electron/store/migrations";
import type { TableDef } from "../../electron/store/sql/tableDef";

export const notes: CollectionSpec<{ title: string; body: string; pinned: boolean }> = {
  name: "notes", version: 1, max: 1000,
  heal: (raw) => isObject(raw) ? { title: str(raw.title, 200), body: str(raw.body, 100_000), pinned: bool(raw.pinned, false) } : null,
};
export const tasks: CollectionSpec<{ title: string; done: boolean; due: string | null }> = {
  name: "tasks", version: 1, max: 2000,
  heal: (raw) => {
    if (!isObject(raw)) return null;
    const title = str(raw.title, 500);
    return title.trim() === "" ? null : { title, done: bool(raw.done, false), due: isoDate(raw.due) };
  },
};
export const snippets: CollectionSpec<{ label: string; text: string }> = {
  name: "snippets", version: 1, max: 200,
  heal: (raw) => {
    if (!isObject(raw)) return null;
    const text = str(raw.text, 20_000);
    return text === "" ? null : { label: str(raw.label, 100), text };
  },
};

const col = (column: string, type: "text" | "bool" = "text") => ({ column, path: column, type });
export const TABLES: Record<"notes" | "tasks" | "snippets", TableDef> = {
  notes: { table: "notes", fk: "note_id", children: [], cols: [col("title"), col("body"), col("pinned", "bool")] },
  tasks: { table: "tasks", fk: "task_id", children: [], cols: [col("title"), col("done", "bool"), col("due")] },
  snippets: { table: "snippets", fk: "snippet_id", children: [], cols: [col("label"), col("text")] },
};
export const ORDER = ["notes", "tasks", "snippets"] as const;

const BASE = "id TEXT PRIMARY KEY CHECK (length(id) = 16), created_at INTEGER NOT NULL, updated_at INTEGER NOT NULL, position INTEGER NOT NULL";
export const TEST_MIGRATIONS: readonly Migration[] = [{
  version: 1, name: "initial+samples",
  sql: `${INITIAL.sql}
CREATE TABLE notes (${BASE}, title TEXT NOT NULL DEFAULT '', body TEXT NOT NULL DEFAULT '', pinned INTEGER NOT NULL DEFAULT 0);
CREATE TABLE tasks (${BASE}, title TEXT NOT NULL CHECK (title <> ''), done INTEGER NOT NULL DEFAULT 0 CHECK (done IN (0, 1)),
  due TEXT CHECK (due IS NULL OR due GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]'));
CREATE TABLE snippets (${BASE}, label TEXT NOT NULL DEFAULT '', text TEXT NOT NULL CHECK (text <> ''));`,
}];
