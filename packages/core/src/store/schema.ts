// The companion database as Drizzle tables. The SQL that creates them is in migrations.ts; a
// change here needs a new migration there (tests/store/database.test.ts compares the two).
import { blob, index, integer, sqliteTable, text } from "drizzle-orm/sqlite-core";

export const documents = sqliteTable(
  "documents",
  {
    id: text("id").primaryKey(),
    kind: text("kind").notNull(),
    /** JSON; null for a tombstone. */
    body: text("body"),
    revT: integer("rev_t").notNull(),
    revD: text("rev_d").notNull(),
    deleted: integer("deleted", { mode: "boolean" }).notNull(),
    updatedMs: integer("updated_ms").notNull(),
  },
  (table) => [index("documents_kind").on(table.kind)],
);

/** The paired headset; one row at most. */
export const devices = sqliteTable("devices", {
  deviceId: text("device_id").primaryKey(),
  name: text("name").notNull(),
  secret: blob("secret", { mode: "buffer" }).notNull(),
  pairedMs: integer("paired_ms").notNull(),
  lastSeenMs: integer("last_seen_ms"),
  lastSyncMs: integer("last_sync_ms"),
});

export const pictures = sqliteTable("pictures", {
  scanId: text("scan_id").primaryKey(),
  fileName: text("file_name").notNull(),
  bytes: integer("bytes").notNull(),
  sha256: text("sha256").notNull(),
  updatedMs: integer("updated_ms").notNull(),
});

export const chatThreads = sqliteTable("chat_threads", {
  id: text("id").primaryKey(),
  title: text("title").notNull(),
  createdMs: integer("created_ms").notNull(),
  updatedMs: integer("updated_ms").notNull(),
});

export const chatMessages = sqliteTable(
  "chat_messages",
  {
    id: text("id").primaryKey(),
    threadId: text("thread_id")
      .notNull()
      .references(() => chatThreads.id, { onDelete: "cascade" }),
    seq: integer("seq").notNull(),
    role: text("role", { enum: ["user", "assistant"] }).notNull(),
    createdMs: integer("created_ms").notNull(),
    /** JSON: the text and the tool calls. */
    parts: text("parts").notNull(),
  },
  (table) => [index("chat_messages_thread").on(table.threadId, table.seq)],
);

export const settings = sqliteTable("settings", {
  key: text("key").primaryKey(),
  value: text("value").notNull(),
});

/** Encrypted by the host's cipher; never plain text. */
export const secrets = sqliteTable("secrets", {
  name: text("name").primaryKey(),
  value: blob("value", { mode: "buffer" }).notNull(),
});

export const meta = sqliteTable("meta", {
  key: text("key").primaryKey(),
  value: text("value").notNull(),
});
