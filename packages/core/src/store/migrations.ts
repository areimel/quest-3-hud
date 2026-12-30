// The ordered schema migrations, as strings because the bundled app cannot load files. Never
// edit a shipped one: append the next version.

export interface Migration {
  version: number;
  sql: string;
}

const initial = `
CREATE TABLE documents (
  id TEXT PRIMARY KEY,
  kind TEXT NOT NULL,
  body TEXT,
  rev_t INTEGER NOT NULL,
  rev_d TEXT NOT NULL,
  deleted INTEGER NOT NULL,
  updated_ms INTEGER NOT NULL
);
CREATE INDEX documents_kind ON documents (kind);
CREATE TABLE devices (
  device_id TEXT PRIMARY KEY,
  name TEXT NOT NULL,
  secret BLOB NOT NULL,
  paired_ms INTEGER NOT NULL,
  last_seen_ms INTEGER
);
CREATE TABLE pictures (
  scan_id TEXT PRIMARY KEY,
  file_name TEXT NOT NULL,
  bytes INTEGER NOT NULL,
  sha256 TEXT NOT NULL,
  updated_ms INTEGER NOT NULL
);
CREATE TABLE chat_threads (
  id TEXT PRIMARY KEY,
  title TEXT NOT NULL,
  created_ms INTEGER NOT NULL,
  updated_ms INTEGER NOT NULL
);
CREATE TABLE chat_messages (
  id TEXT PRIMARY KEY,
  thread_id TEXT NOT NULL REFERENCES chat_threads (id) ON DELETE CASCADE,
  seq INTEGER NOT NULL,
  role TEXT NOT NULL,
  created_ms INTEGER NOT NULL,
  parts TEXT NOT NULL
);
CREATE INDEX chat_messages_thread ON chat_messages (thread_id, seq);
CREATE TABLE settings (key TEXT PRIMARY KEY, value TEXT NOT NULL);
CREATE TABLE secrets (name TEXT PRIMARY KEY, value BLOB NOT NULL);
CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
`;

const lastSync = `
ALTER TABLE devices ADD COLUMN last_sync_ms INTEGER;
`;

export const MIGRATIONS: readonly Migration[] = [
  { version: 1, sql: initial },
  { version: 2, sql: lastSync },
];
