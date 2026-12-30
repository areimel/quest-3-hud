// Assistant threads and streamed replies.
import { CHAT_MESSAGE_MAX_LENGTH } from "@quest3hud/schema/chat";
import { z } from "zod";

import { confirmation } from "./confirmation.ts";
import { defineOp, defineOps } from "./types.ts";

const threadSchema = z.object({
  id: z.string(),
  title: z.string(),
  createdMs: z.number(),
  updatedMs: z.number(),
});

const messageSchema = z.object({
  id: z.string(),
  role: z.enum(["user", "assistant"]),
  text: z.string(),
  createdMs: z.number(),
  toolCalls: z
    .array(z.object({ toolCallId: z.string(), name: z.string(), ok: z.boolean().optional() }))
    .optional(),
});

const threadId = z.string().min(1).max(100).describe("Id of a chat thread");
const done = z.object({ ok: z.boolean() });

const threads = defineOp({
  name: "chat.threads",
  summary: "List the assistant's chat threads.",
  input: z.object({}),
  output: z.object({ threads: z.array(threadSchema) }),
  mutates: false,
  destructive: false,
  run: async (ctx) => ({ threads: await ctx.chat.threads() }),
});

const create = defineOp({
  name: "chat.create",
  summary: "Start a new chat thread.",
  input: z.object({ title: z.string().max(200).optional().describe("Name of the thread") }),
  output: z.object({ thread: threadSchema }),
  mutates: true,
  destructive: false,
  run: async (ctx, { title }) => ({ thread: await ctx.chat.create(title) }),
});

const get = defineOp({
  name: "chat.get",
  summary: "Read one chat thread and its messages.",
  input: z.object({ threadId }),
  output: z.object({ thread: threadSchema, messages: z.array(messageSchema) }),
  mutates: false,
  destructive: false,
  run: (ctx, input) => ctx.chat.get(input.threadId),
});

const send = defineOp({
  name: "chat.send",
  summary: "Send a message to the assistant; the reply arrives as events.",
  input: z.object({
    threadId,
    text: z.string().trim().min(1).max(CHAT_MESSAGE_MAX_LENGTH).describe("What to tell the assistant"),
  }),
  output: z.object({ message: messageSchema }),
  mutates: true,
  destructive: false,
  streams: true,
  run: async (ctx, input) => ({ message: await ctx.chat.send(ctx, input.threadId, input.text) }),
});

// The next two only answer a running reply, so they must not wait for the store lock.
const confirmTool = defineOp({
  name: "chat.confirmTool",
  summary: "Allow or refuse a destructive action the assistant is waiting on.",
  input: z.object({
    threadId,
    toolCallId: z.string().min(1).max(200).describe("Id from the chat.confirm event"),
    allow: z.boolean().describe("True to let it run"),
  }),
  output: done,
  mutates: false,
  destructive: false,
  async run(ctx, input) {
    await ctx.chat.confirmTool(input.threadId, input.toolCallId, input.allow);
    return { ok: true };
  },
});

const stop = defineOp({
  name: "chat.stop",
  summary: "Stop the reply the assistant is writing.",
  input: z.object({ threadId }),
  output: done,
  mutates: false,
  destructive: false,
  async run(ctx, input) {
    await ctx.chat.stop(input.threadId);
    return { ok: true };
  },
});

const remove = defineOp({
  name: "chat.delete",
  summary: "Delete a chat thread and its messages.",
  input: z.object({ threadId }),
  output: done,
  mutates: true,
  destructive: true,
  async confirm(ctx, input) {
    const { thread, messages } = await ctx.chat.get(input.threadId);
    return confirmation(`the chat "${thread.title}" (${thread.id})`, { threadId: thread.id }, [
      thread.id,
      thread.title,
      messages.length,
    ]);
  },
  async run(ctx, input) {
    await ctx.chat.delete(input.threadId);
    return { ok: true };
  },
});

export const chatOps = defineOps(threads, create, get, send, confirmTool, stop, remove);
