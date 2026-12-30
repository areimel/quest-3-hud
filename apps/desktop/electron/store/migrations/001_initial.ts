// Schema 001: the meta and settings tables. Never edit a shipped migration: add 002_*.ts and list it in index.ts.
import type { Migration } from "./index";

const sql = `
CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT NOT NULL) WITHOUT ROWID;
CREATE TABLE settings (key TEXT PRIMARY KEY, value TEXT NOT NULL) WITHOUT ROWID;
`;

export const INITIAL: Migration = { version: 1, name: "initial", sql };
