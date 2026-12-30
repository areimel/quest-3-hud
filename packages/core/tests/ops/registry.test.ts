import { describe, expect, it } from "vitest";
import { z } from "zod";
import { OpError } from "../../src/ops/errors.ts";
import { allOps, createRegistry, describeOps, surfaceExceptions } from "../../src/ops/registry.ts";
import { createTestContext } from "../../src/ops/testing.ts";
import { defineOp, defineOps } from "../../src/ops/types.ts";

const addLine = defineOp({
  name: "notes.addLine",
  summary: "Add a line to a note list.",
  input: z.object({
    listId: z.string().describe("The list"),
    text: z.string().min(1).describe("The line"),
    isCheckbox: z.boolean().default(true).describe("Whether it can be ticked"),
  }),
  output: z.object({ count: z.number() }),
  mutates: true,
  destructive: false,
  async run(ctx, input) {
    // Inference: a default makes the field certain inside run.
    const isCheckbox: boolean = input.isCheckbox;
    const id = `notes/${input.listId}` as const;
    const list = await ctx.store.get<{ lines: unknown[] }>(id);
    if (!list) throw new OpError("not_found", "No such list.");
    const lines = [...list.body.lines, { text: input.text, isCheckbox }];
    await ctx.store.commit([{ id, body: { lines } }]);
    return { count: lines.length };
  },
});

const setKey = defineOp({
  name: "ai.setKey",
  summary: "Store a key.",
  input: z.object({ key: z.string().describe("The key") }),
  output: z.object({ ok: z.boolean() }),
  mutates: true,
  destructive: false,
  run: () => ({ ok: true }),
});

const broken = defineOp({
  name: "chat.broken",
  summary: "Misbehaves.",
  input: z
    .object({ crash: z.boolean().optional().describe("Throw instead") })
    .refine((v) => v.crash !== false, "crash must not be false"),
  output: z.object({ count: z.number() }),
  mutates: false,
  destructive: false,
  run(_ctx, input) {
    if (input.crash) throw new Error("sk-secret-value");
    return { count: "three" as unknown as number };
  },
});

const registry = createRegistry(defineOps(addLine, setKey, broken));
const seeded = () => createTestContext({ documents: { "notes/bench": { lines: [] } } });
const codeOf = (promise: Promise<unknown>) =>
  promise.then(
    () => "resolved",
    (error: unknown) => (error instanceof OpError ? error.code : "other"),
  );

describe("invoke", () => {
  it("validates, runs, reports mutation and emits one change", async () => {
    const ctx = seeded();
    const result = await registry.invoke(ctx, "notes.addLine", { listId: "bench", text: "Glue" });
    expect(result).toEqual({ output: { count: 1 }, mutated: true });
    expect(ctx.changes).toEqual([{ ids: ["notes/bench"], origin: "local" }]);
  });

  it("does not lose edits made at the same time", async () => {
    const ctx = seeded();
    const add = (text: string) =>
      registry.invoke(ctx, "notes.addLine", { listId: "bench", text });
    await Promise.all([add("a"), add("b")]);
    const list = await ctx.store.get<{ lines: unknown[] }>("notes/bench");
    expect(list?.body.lines).toHaveLength(2);
  });

  it("rejects bad input, unknown fields and failed refinements as invalid", async () => {
    const ctx = seeded();
    const call = (name: string, input?: unknown) => codeOf(registry.invoke(ctx, name, input));
    expect(await call("notes.addLine", { listId: "bench" })).toBe("invalid");
    expect(await call("notes.addLine", { listId: "bench", text: "a", txet: "b" })).toBe("invalid");
    expect(await call("chat.broken", { crash: false })).toBe("invalid");
    expect(await call("notes.nothing")).toBe("not_found");
    expect(await call("notes.addLine", { listId: "gone", text: "a" })).toBe("not_found");
  });

  it("validates output and hides the message of an unknown error", async () => {
    const ctx = seeded();
    expect(await codeOf(registry.invoke(ctx, "chat.broken"))).toBe("unavailable");
    const error = await registry.invoke(ctx, "chat.broken", { crash: true }).catch((e) => e);
    expect(error).toBeInstanceOf(OpError);
    expect(`${error.message} ${ctx.logs.join()}`).not.toContain("sk-secret");
  });
});

describe("createRegistry", () => {
  it("rejects duplicate names", () => {
    expect(() => createRegistry([setKey, setKey])).toThrow(/Duplicate/);
  });

  it("refuses a destructive operation that cannot say what it destroys", () => {
    const op = defineOp({
      name: "things.remove",
      summary: "Remove.",
      input: z.object({}),
      output: z.object({}),
      mutates: true,
      destructive: true,
      run: () => ({}),
    });
    expect(() => createRegistry([op])).toThrow(/no confirm/);
    expect(allOps.filter((each) => each.destructive && !each.confirm)).toEqual([]);
  });

  it("demands a description on every input field, nested ones too", () => {
    const op = defineOp({
      name: "ai.setModels",
      summary: "Choose models.",
      input: z.object({ model: z.object({ name: z.string() }).describe("The model") }),
      output: z.object({}),
      mutates: true,
      destructive: false,
      run: () => ({}),
    });
    expect(() => createRegistry([op])).toThrow(/model\.name/);
  });
});

describe("describeOps", () => {
  it("is plain, stable JSON", () => {
    const first = registry.describeOps();
    expect(JSON.parse(JSON.stringify(first))).toEqual(first);
    expect(registry.describeOps()).toEqual(first);
    expect(first[0]).toMatchObject({
      name: "notes.addLine",
      group: "notes",
      verb: "addLine",
      toolName: "notes_addLine",
      mutates: true,
      streams: false,
      inputSchema: { required: ["listId", "text"], additionalProperties: false },
      outputSchema: { type: "object" },
    });
  });

  it("builds the real registry", () => {
    expect(describeOps()).toHaveLength(allOps.length);
  });
});

describe("surface exceptions", () => {
  it("keeps secrets and the chat operations away from the chat assistant, and keys away from MCP", () => {
    const names = (surface: "chat" | "cli") => registry.opsFor(surface).map((op) => op.name);
    expect(names("chat")).toEqual(["notes.addLine"]);
    expect(names("cli")).toEqual(["notes.addLine", "ai.setKey", "chat.broken"]);
    expect(registry.describeOps()[1]?.surfaces).toEqual(["desktop", "cli"]);
  });

  it("gives a reason for each", () => {
    expect(surfaceExceptions.map((e) => e.match)).toEqual(["pair.start", "pair.start", "ai.setKey", "ai.setKey", "chat.*", "catalog.export"]);
    expect(surfaceExceptions.every((e) => e.reason)).toBe(true);
  });
});
