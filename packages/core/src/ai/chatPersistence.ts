// Where threads are kept: the shape of the store's `ChatStore`, and an in-memory one for tests.
import { randomUUID } from "node:crypto";

import type { ChatMessage, ChatThread } from "../ops/context.ts";
import { OpError } from "../ops/errors.ts";

export type NewChatMessage = Pick<ChatMessage, "role" | "text" | "toolCalls"> &
  Partial<Pick<ChatMessage, "id" | "createdMs">>;

export interface ChatPersistence {
  /** The most recently used first. */
  threads(): Promise<ChatThread[]>;
  create(title?: string): Promise<ChatThread>;
  /** Messages oldest first. The methods below throw OpError `not_found`. */
  get(threadId: string): Promise<{ thread: ChatThread; messages: ChatMessage[] }>;
  append(threadId: string, message: NewChatMessage): Promise<ChatMessage>;
  rename(threadId: string, title: string): Promise<ChatThread>;
  delete(threadId: string): Promise<void>;
}

export const DEFAULT_TITLE = "New chat";

export function createMemoryChatPersistence(now: () => number = Date.now): ChatPersistence {
  const entries = new Map<string, { thread: ChatThread; messages: ChatMessage[] }>();
  const find = (id: string) => {
    const entry = entries.get(id);
    if (!entry) throw new OpError("not_found", "That chat does not exist.");
    return entry;
  };
  return {
    threads: async () =>
      [...entries.values()]
        .map((entry) => ({ ...entry.thread }))
        .sort((a, b) => b.updatedMs - a.updatedMs),
    async create(title) {
      const time = now();
      const thread = {
        id: randomUUID(),
        title: title?.trim() || DEFAULT_TITLE,
        createdMs: time,
        updatedMs: time,
      };
      entries.set(thread.id, { thread, messages: [] });
      return { ...thread };
    },
    get: async (id) => structuredClone(find(id)),
    async append(id, { role, text, toolCalls, id: messageId, createdMs }) {
      const entry = find(id);
      const message = {
        id: messageId ?? randomUUID(),
        createdMs: createdMs ?? now(),
        role,
        text,
        ...(toolCalls ? { toolCalls } : {}),
      };
      entry.messages.push(structuredClone(message));
      entry.thread.updatedMs = now();
      return message;
    },
    async rename(id, title) {
      const entry = find(id);
      entry.thread.title = title.trim() || DEFAULT_TITLE;
      return { ...entry.thread };
    },
    async delete(id) {
      find(id);
      entries.delete(id);
    },
  };
}
