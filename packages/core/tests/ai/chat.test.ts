import { defaultDocuments } from "@quest3hud/schema/documents/kinds";
import type { NoteList } from "@quest3hud/schema/documents/notes";
import { APICallError } from "ai";
import { MockLanguageModelV4 } from "ai/test";
import { describe, expect, it, vi } from "vitest";
import { z } from "zod";

import { CHAT_IDLE_TIMEOUT_MS, createChatControl } from "../../src/ai/chat.ts";
import type { ChatControlDeps } from "../../src/ai/chat.ts";
import { createMemoryChatPersistence } from "../../src/ai/chatPersistence.ts";
import type { ToolRegistry } from "../../src/ai/chatTools.ts";
import type { DocumentChange, OpEvent } from "../../src/ops/context.ts";
import { createRegistry } from "../../src/ops/registry.ts";
import { createTestContext } from "../../src/ops/testing.ts";
import { defineOp } from "../../src/ops/types.ts";

const KEY = "sk-test-do-not-leak-123";

type Stream = Awaited<ReturnType<MockLanguageModelV4["doStream"]>>["stream"];
type Part = Stream extends ReadableStream<infer P> ? P : never;

const usage = {
  inputTokens: { total: 1, noCache: 1, cacheRead: 0, cacheWrite: 0 },
  outputTokens: { total: 1, text: 1, reasoning: 0 },
};

const finish = (unified: "stop" | "tool-calls"): Part => ({
  type: "finish",
  finishReason: { unified, raw: undefined },
  usage,
});

function step(...parts: Part[]) {
  return {
    stream: new ReadableStream<Part>({
      start(controller) {
        for (const part of parts) controller.enqueue(part);
        controller.close();
      },
    }),
  };
}

const says = (text: string) =>
  step(
    { type: "text-start", id: "1" },
    { type: "text-delta", id: "1", delta: text },
    { type: "text-end", id: "1" },
    finish("stop"),
  );

const calls = (toolName: string, input: object, toolCallId = "call-1") =>
  step(
    { type: "tool-call", toolCallId, toolName, input: JSON.stringify(input) },
    finish("tool-calls"),
  );

/** Answers the model's requests with these steps in turn. */
function scripted(...steps: ReturnType<typeof step>[]) {
  let next = 0;
  return new MockLanguageModelV4({ doStream: async () => steps[next++]! });
}

const ran = vi.fn();
const op = (name: `${string}.${string}`, destructive = false) =>
  defineOp({
    name,
    summary: `Runs ${name}.`,
    input: z.object({ id: z.string().describe("An id") }),
    output: z.object({ done: z.string() }),
    mutates: destructive,
    destructive,
    confirm: (_, input) => ({ target: input.id, fingerprint: input.id, input }),
    run: (_, { id }) => {
      ran(name, id);
      return { done: id };
    },
  });

const fake = createRegistry(
  [op("things.list"), op("things.remove", true), op("things.secret")],
  [{ surface: "chat", match: "things.secret", reason: "test" }],
);
const registry: ToolRegistry = fake;

async function setup(model: MockLanguageModelV4, deps: Partial<ChatControlDeps> = {}) {
  ran.mockClear();
  const persistence = createMemoryChatPersistence();
  const events: OpEvent[] = [];
  const ctx = createTestContext({ overrides: { emit: (event) => void events.push(event) } });
  const chat = createChatControl({
    persistence,
    registry,
    settings: ctx.settings,
    keys: { reveal: async () => KEY },
    env: {},
    createModel: () => model,
    ...deps,
  });
  const thread = await chat.create();
  const event = <T extends OpEvent["type"]>(type: T) =>
    vi.waitFor(() => {
      const found = events.find((e) => e.type === type);
      if (!found) throw new Error(`no ${type}`);
      return found;
    });
  return { chat, ctx, events, thread, event };
}

describe("chat", () => {
  it("offers every chat operation as a tool, runs it and saves the reply", async () => {
    const model = scripted(calls("things_list", { id: "a" }), says("Done."));
    const { chat, ctx, events, thread } = await setup(model);
    const message = await chat.send(ctx, thread.id, "List my things");

    const offered = model.doStreamCalls[0]?.tools?.map((t) => t.name);
    expect(offered).toEqual(["things_list", "things_remove"]);
    expect(ran).toHaveBeenCalledWith("things.list", "a");
    expect(events.map((e) => e.type)).toEqual(["chat.toolCall", "chat.toolResult", "chat.delta"]);
    expect(message).toMatchObject({
      text: "Done.",
      toolCalls: [{ toolCallId: "call-1", name: "things.list", ok: true }],
    });
    const saved = await chat.get(thread.id);
    expect(saved.thread.title).toBe("List my things");
    expect(saved.messages.map((m) => m.role)).toEqual(["user", "assistant"]);
  });

  it("builds tools for every chat operation of the app's registry", async () => {
    const { opsFor } = await import("../../src/ops/registry.ts");
    const model = scripted(says("Hi."));
    const { chat, ctx, thread } = await setup(model, { registry: undefined });
    await chat.send(ctx, thread.id, "Hi");
    const names = model.doStreamCalls[0]?.tools?.map((t) => t.name) ?? [];
    expect(names).toEqual(opsFor("chat").map((o) => o.name.replace(".", "_")));
    expect(names).not.toContain("ai_setKey");
  });

  it.each([
    [true, true],
    [false, false],
  ])("waits for confirmation of a destructive tool (allow %s)", async (allow, runs) => {
    const model = scripted(calls("things_remove", { id: "a" }), says("Ok."));
    const { chat, ctx, thread, event } = await setup(model);
    const sending = chat.send(ctx, thread.id, "Remove a");
    await event("chat.confirm");
    expect(ran).not.toHaveBeenCalled();
    await chat.confirmTool(thread.id, "call-1", allow);
    const message = await sending;
    expect(ran.mock.calls.length > 0).toBe(runs);
    expect(message.toolCalls?.[0]?.ok).toBe(runs);
    expect(JSON.stringify(model.doStreamCalls[1]?.prompt).includes("Refused")).toBe(!runs);
  });

  async function removeLine(change: boolean, deps: Partial<ChatControlDeps> = {}) {
    const model = scripted(calls("notes_removeLine", { listId: "TO-DO", index: 0 }), says("Ok."));
    const rig = await setup(model, { registry: undefined, ...deps });
    const { chat, ctx, thread, events, event } = rig;
    for (const { id, body } of defaultDocuments()) await ctx.store.commit([{ id, body } as DocumentChange]);
    const lines = async () => (await ctx.store.get<NoteList>("notes/to-do"))!.body.lines;
    const before = await lines();
    const sending = chat.send(ctx, thread.id, "Remove the first line");
    const asked = await event("chat.confirm");
    if (change) {
      const body = { id: "to-do", name: "To-do", lines: [{ text: "new", isCheckbox: false, done: false }, ...before] };
      await ctx.store.commit([{ id: "notes/to-do", body }]);
    }
    return { ...rig, asked, before, lines, sending, model, result: () => events.find((e) => e.type === "chat.toolResult") };
  }

  it("says what will go, and removes it when nothing moved", async () => {
    const { chat, thread, asked, before, lines, sending, result } = await removeLine(false);
    expect(asked).toMatchObject({ target: `line 1 of the list "To-do" (to-do): "${before[0]!.text}"` });
    await chat.confirmTool(thread.id, "call-1", true);
    await sending;
    expect(await lines()).toEqual(before.slice(1));
    expect(result()).toMatchObject({ ok: true });
    expect(result()).not.toHaveProperty("reason");
  });

  it("does nothing when the line moved while the person was deciding", async () => {
    const { chat, thread, before, lines, sending, result, model } = await removeLine(true);
    await chat.confirmTool(thread.id, "call-1", true);
    await sending;
    expect(await lines()).toHaveLength(before.length + 1);
    const message = "That changed while you were deciding, so nothing was done.";
    expect(result()).toMatchObject({ ok: false, reason: "changed", result: message });
    expect(JSON.stringify(model.doStreamCalls[1]?.prompt)).toContain(message);
  });

  it.each([
    ["refused", {}],
    ["timedOut", { confirmTimeoutMs: 10 }],
    ["stopped", {}],
  ] as const)("says that a call was %s", async (reason, deps) => {
    const { chat, thread, sending, result } = await removeLine(false, deps);
    if (reason === "refused") await chat.confirmTool(thread.id, "call-1", false);
    if (reason === "stopped") await chat.stop(thread.id);
    await sending;
    expect(result()).toMatchObject({ ok: false, reason });
  });

  it("refuses a destructive tool when nobody answers", async () => {
    const model = scripted(calls("things_remove", { id: "a" }), says("Not removed."));
    const { chat, ctx, thread } = await setup(model, { confirmTimeoutMs: 10 });
    const message = await chat.send(ctx, thread.id, "Remove a");
    expect(ran).not.toHaveBeenCalled();
    expect(message.toolCalls?.[0]?.ok).toBe(false);
    await expect(chat.confirmTool(thread.id, "call-1", true)).rejects.toMatchObject({
      code: "not_found",
    });
  });

  it("stops a reply, and refuses a second message while one is running", async () => {
    const model = new MockLanguageModelV4({
      doStream: async ({ abortSignal }) => ({
        stream: new ReadableStream<Part>({
          start(controller) {
            controller.enqueue({ type: "text-start", id: "1" });
            controller.enqueue({ type: "text-delta", id: "1", delta: "Half" });
            abortSignal?.addEventListener("abort", () => controller.error(abortSignal.reason));
          },
        }),
      }),
    });
    const { chat, ctx, thread, event } = await setup(model);
    const sending = chat.send(ctx, thread.id, "Go");
    await event("chat.delta");
    await expect(chat.send(ctx, thread.id, "Again")).rejects.toMatchObject({ code: "conflict" });
    await chat.stop(thread.id);
    await expect(sending).resolves.toMatchObject({ text: "Half" });
  });

  it.each([
    ["never answers", [] as Part[], ""],
    ["goes quiet", [{ type: "text-start", id: "1" }, { type: "text-delta", id: "1", delta: "Half" }] as Part[], "Half"],
  ])("gives up on a provider that %s", async (_, parts, partial) => {
    const model = new MockLanguageModelV4({
      doStream: async ({ abortSignal }) => ({
        stream: new ReadableStream<Part>({
          start(controller) {
            for (const part of parts) controller.enqueue(part);
            abortSignal?.addEventListener("abort", () => controller.error(abortSignal.reason));
          },
        }),
      }),
    });
    const { chat, ctx, thread } = await setup(model);
    vi.useFakeTimers();
    try {
      const sending = chat.send(ctx, thread.id, "Go").catch((e: unknown) => e);
      await vi.advanceTimersByTimeAsync(CHAT_IDLE_TIMEOUT_MS + 1000);
      expect(await sending).toMatchObject({
        code: "unavailable",
        message: "The AI provider did not answer in time.",
      });
    } finally {
      vi.useRealTimers();
    }
    const saved = await chat.get(thread.id);
    expect(saved.messages.map((m) => m.text)).toEqual(partial ? ["Go", partial] : ["Go"]);
  });

  it("does not count the wait for a confirmation as silence from the provider", async () => {
    const model = scripted(calls("things_remove", { id: "a" }), says("Ok."));
    const { chat, ctx, thread, events } = await setup(model, {
      confirmTimeoutMs: 3 * CHAT_IDLE_TIMEOUT_MS,
    });
    vi.useFakeTimers();
    try {
      const sending = chat.send(ctx, thread.id, "Remove a");
      await vi.advanceTimersByTimeAsync(2 * CHAT_IDLE_TIMEOUT_MS);
      expect(events.map((e) => e.type)).toContain("chat.confirm");
      await chat.confirmTool(thread.id, "call-1", true);
      await vi.advanceTimersByTimeAsync(10);
      expect(await sending).toMatchObject({ text: "Ok." });
    } finally {
      vi.useRealTimers();
    }
  });

  it("stops while a confirmation is open", async () => {
    const model = scripted(calls("things_remove", { id: "a" }), says("never"));
    const { chat, ctx, thread, event } = await setup(model);
    const sending = chat.send(ctx, thread.id, "Remove a");
    await event("chat.confirm");
    await chat.stop(thread.id);
    await sending;
    expect(ran).not.toHaveBeenCalled();
  });

  it("can delete a thread while its reply is waiting", async () => {
    const model = scripted(calls("things_remove", { id: "a" }), says("never"));
    const { chat, ctx, thread, event } = await setup(model);
    const sending = chat.send(ctx, thread.id, "Remove a");
    await event("chat.confirm");
    await chat.delete(thread.id);
    await sending;
    await expect(chat.get(thread.id)).rejects.toMatchObject({ code: "not_found" });
  });

  it("never shows a key when the provider fails", async () => {
    const printed = [vi.spyOn(console, "error"), vi.spyOn(console, "warn")];
    const error = new APICallError({
      message: `bad key ${KEY}`,
      url: "https://provider.example",
      requestBodyValues: { key: KEY },
      statusCode: 401,
      isRetryable: false,
    });
    const model = new MockLanguageModelV4({
      doStream: async () => {
        throw error;
      },
    });
    const { chat, ctx, events, thread } = await setup(model);
    const failure = await chat.send(ctx, thread.id, "Hi").catch((e: Error) => e);
    expect(failure).toMatchObject({ code: "unauthorized" });
    expect(JSON.stringify([String(failure), events, ctx.logs])).not.toContain(KEY);
    for (const spy of printed) expect(spy).not.toHaveBeenCalled();
    vi.restoreAllMocks();
  });

  it("says what is missing when no provider is set up", async () => {
    const { chat, ctx, thread } = await setup(scripted(), { keys: null });
    await expect(chat.send(ctx, thread.id, "Hi")).rejects.toMatchObject({
      code: "unavailable",
      message: "No AI provider is set up on the PC.",
    });
    expect((await chat.get(thread.id)).messages).toEqual([]);
  });
});
