// Chat threads and their messages, for the AI module.
import { randomUUID } from "node:crypto";
import { asc, desc, eq, max } from "drizzle-orm";
import type { ChatMessage, ChatThread } from "../ops/context.ts";
import { OpError } from "../ops/errors.ts";
import type { Database } from "./db.ts";
import { chatMessages, chatThreads } from "./schema.ts";

export type NewChatMessage = Pick<ChatMessage, "role" | "text" | "toolCalls"> &
  Partial<Pick<ChatMessage, "id" | "createdMs">>;

export interface ChatStore {
  /** The most recently used first. */
  threads(): Promise<ChatThread[]>;
  create(title?: string): Promise<ChatThread>;
  /** Messages in the order they were appended. The methods below throw OpError `not_found`. */
  get(threadId: string): Promise<{ thread: ChatThread; messages: ChatMessage[] }>;
  append(threadId: string, message: NewChatMessage): Promise<ChatMessage>;
  rename(threadId: string, title: string): Promise<ChatThread>;
  delete(threadId: string): Promise<void>;
}

export const DEFAULT_TITLE = "New chat";

type Parts = Pick<ChatMessage, "text" | "toolCalls">;

export function createChatStore(database: Database, now: () => number): ChatStore {
  const { orm } = database;

  async function thread(threadId: string): Promise<ChatThread> {
    const rows = await orm.select().from(chatThreads).where(eq(chatThreads.id, threadId));
    if (!rows[0]) throw new OpError("not_found", "That chat does not exist.");
    return rows[0];
  }

  return {
    threads: () =>
      database.run(async () =>
        orm.select().from(chatThreads).orderBy(desc(chatThreads.updatedMs)),
      ),
    create: (title) =>
      database.run(async () => {
        const time = now();
        const created = {
          id: randomUUID(),
          title: title?.trim() || DEFAULT_TITLE,
          createdMs: time,
          updatedMs: time,
        };
        await orm.insert(chatThreads).values(created);
        return created;
      }),
    get: (threadId) =>
      database.run(async () => {
        const found = await thread(threadId);
        const rows = await orm
          .select()
          .from(chatMessages)
          .where(eq(chatMessages.threadId, threadId))
          .orderBy(asc(chatMessages.seq));
        const messages = rows.map((row) => ({
          id: row.id,
          role: row.role,
          createdMs: row.createdMs,
          ...(JSON.parse(row.parts) as Parts),
        }));
        return { thread: found, messages };
      }),
    append: (threadId, { id = randomUUID(), createdMs = now(), role, text, toolCalls }) =>
      database.transaction(async () => {
        await thread(threadId);
        const last = await orm
          .select({ seq: max(chatMessages.seq) })
          .from(chatMessages)
          .where(eq(chatMessages.threadId, threadId));
        const parts: Parts = { text, ...(toolCalls ? { toolCalls } : {}) };
        await orm.insert(chatMessages).values({
          id,
          threadId,
          seq: (last[0]?.seq ?? 0) + 1,
          role,
          createdMs,
          parts: JSON.stringify(parts),
        });
        await orm
          .update(chatThreads)
          .set({ updatedMs: now() })
          .where(eq(chatThreads.id, threadId));
        return { id, role, createdMs, ...parts };
      }),
    rename: (threadId, title) =>
      database.transaction(async () => {
        const found = await thread(threadId);
        const renamed = { ...found, title: title.trim() || DEFAULT_TITLE };
        await orm
          .update(chatThreads)
          .set({ title: renamed.title })
          .where(eq(chatThreads.id, threadId));
        return renamed;
      }),
    delete: (threadId) =>
      database.transaction(async () => {
        await thread(threadId);
        await orm.delete(chatThreads).where(eq(chatThreads.id, threadId));
      }),
  };
}
