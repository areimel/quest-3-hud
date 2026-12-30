import { limits } from "@quest3hud/schema/contract";
import { defaultDocuments } from "@quest3hud/schema/documents/kinds";
import type { NoteList } from "@quest3hud/schema/documents/notes";
import type { Profile } from "@quest3hud/schema/documents/profile";
import { shippedProfile } from "@quest3hud/schema/shipped";
import { describe, expect, it } from "vitest";
import type { DocumentId } from "../../src/ops/context.ts";
import { notesOps } from "../../src/ops/notes.ts";
import { createRegistry } from "../../src/ops/registry.ts";
import { createTestContext } from "../../src/ops/testing.ts";

const registry = createRegistry(notesOps);

function setup(extra: Partial<Record<DocumentId, unknown>> = {}) {
  const seed = Object.fromEntries(defaultDocuments().map(({ id, body }) => [id, body]));
  const ctx = createTestContext({ documents: { ...seed, ...extra } });
  const run = async <T = NoteList>(name: string, input?: unknown) =>
    (await registry.invoke(ctx, name, input)).output as T;
  return { ctx, run };
}

const texts = (list: NoteList) => list.lines.map((line) => line.text);
const todo = { listId: "to-do" };

describe("lists", () => {
  it("lists by name with counts", async () => {
    const { run } = setup();
    expect(await run("notes.lists")).toEqual({
      lists: [
        { id: "bench", name: "Bench", lineCount: 3, openCount: 2 },
        { id: "to-do", name: "To-do", lineCount: 3, openCount: 2 },
      ],
    });
  });

  it("finds a list by id or name, ignoring case", async () => {
    const { run } = setup();
    for (const listId of ["to-do", "TO-DO", " to-do ", "Bench"]) {
      expect((await run("notes.get", { listId })).name.toLowerCase()).toBe(listId.trim().toLowerCase());
    }
    await expect(run("notes.get", { listId: "nothing" })).rejects.toMatchObject({ code: "not_found" });
  });

  it("creates a list with a slug id that no list has", async () => {
    const { run } = setup();
    expect(await run("notes.createList", { name: " Shopping  list " })).toEqual({
      id: "shopping-list",
      name: "Shopping  list",
      lines: [],
    });
    await run("notes.renameList", { listId: "shopping-list", name: "Food" });
    expect((await run("notes.createList", { name: "Shopping list" })).id).toBe("shopping-list-2");
  });

  it("refuses a blank or taken name and cuts a long one", async () => {
    const { run } = setup();
    await expect(run("notes.createList", { name: "  " })).rejects.toMatchObject({ code: "refused" });
    await expect(run("notes.createList", { name: "BENCH" })).rejects.toMatchObject({ code: "refused" });
    await expect(run("notes.renameList", { ...todo, name: "bench" })).rejects.toMatchObject({
      code: "refused",
    });
    const long = await run("notes.createList", { name: "x".repeat(40) });
    expect(long.name).toHaveLength(limits.notes.maxNameLength);
  });

  it("renames with the profiles that name the list in one commit, keeping the id", async () => {
    const own: Profile = {
      ...shippedProfile("desk"),
      id: "mine",
      groups: [
        { id: "g-left", section: "Left", widgets: [{ widget: "notes", options: { list: "TO-DO" } }] },
      ],
    };
    const { ctx, run } = setup({ "profile/mine": own });
    const renamed = await run("notes.renameList", { ...todo, name: "Errands" });
    expect(renamed).toMatchObject({ id: "to-do", name: "Errands" });
    expect(ctx.changes).toHaveLength(1);
    // The untouched shipped desk and roam profiles name To-do, so they become documents.
    expect(ctx.changes[0]?.ids).toEqual(
      expect.arrayContaining(["notes/to-do", "profile/mine", "profile/desk", "profile/roam"]),
    );
    const mine = await ctx.store.get<Profile>("profile/mine");
    expect(mine?.body.groups[0]?.widgets[0]?.options["list"]).toBe("Errands");
    expect(JSON.stringify((await ctx.store.list<Profile>("profile")).map((d) => d.body))).not.toMatch(
      /to-do/i,
    );
  });

  it("makes no change when the name stays", async () => {
    const { ctx, run } = setup();
    await run("notes.renameList", { ...todo, name: "To-do" });
    expect(ctx.changes).toEqual([]);
  });

  it("deletes a list but never the last one", async () => {
    const { ctx, run } = setup();
    expect((await run("notes.deleteList", todo)).name).toBe("To-do");
    expect(await ctx.store.get("notes/to-do")).toBeNull();
    await expect(run("notes.deleteList", { listId: "bench" })).rejects.toMatchObject({
      code: "refused",
    });
  });
});

describe("lines", () => {
  it("adds at the end or at a position", async () => {
    const { run } = setup();
    const added = await run("notes.addLine", { ...todo, text: "  Buy\nsolder " });
    expect(added.lines.at(-1)).toEqual({ text: "Buy solder", isCheckbox: true, done: false });
    const first = await run("notes.addLine", { ...todo, text: "First", isCheckbox: false, index: 0 });
    expect(texts(first)[0]).toBe("First");
    await expect(run("notes.addLine", { ...todo, text: "x", index: 99 })).rejects.toMatchObject({
      code: "not_found",
    });
    await expect(run("notes.addLine", { ...todo, text: " " })).rejects.toMatchObject({
      code: "refused",
    });
  });

  it("cuts a long line and refuses one past the limit of lines", async () => {
    const { run } = setup();
    const cut = await run("notes.addLine", { ...todo, text: "y".repeat(200) });
    expect(texts(cut).at(-1)).toHaveLength(limits.notes.maxLineLength);
    for (let n = cut.lines.length; n < limits.notes.maxLinesPerList; n++) {
      await run("notes.addLine", { ...todo, text: `line ${n}` });
    }
    await expect(run("notes.addLine", { ...todo, text: "one more" })).rejects.toMatchObject({
      code: "refused",
    });
  });

  it("sets text, tick box and done", async () => {
    const { run } = setup();
    const set = await run("notes.setLine", { ...todo, index: 0, text: "Reply", done: true });
    expect(set.lines[0]).toEqual({ text: "Reply", isCheckbox: true, done: true });
    const plain = await run("notes.setLine", { ...todo, index: 0, isCheckbox: false });
    expect(plain.lines[0]).toEqual({ text: "Reply", isCheckbox: false, done: false });
    await expect(run("notes.setLine", { ...todo, index: 0, done: true })).rejects.toMatchObject({
      code: "refused",
    });
  });

  it("refuses blank text, so a line is only ever removed by removeLine", async () => {
    const { run } = setup();
    await expect(run("notes.setLine", { ...todo, index: 1, text: "  " })).rejects.toMatchObject({
      code: "invalid",
    });
  });

  it("toggles tick-box lines only", async () => {
    const { run } = setup();
    expect((await run("notes.toggleLine", { ...todo, index: 0 })).lines[0]?.done).toBe(true);
    expect((await run("notes.toggleLine", { ...todo, index: 0 })).lines[0]?.done).toBe(false);
    await expect(run("notes.toggleLine", { ...todo, index: 2 })).rejects.toMatchObject({
      code: "refused",
    });
  });

  it("moves, removes and clears ticked lines", async () => {
    const { run } = setup();
    expect(texts(await run("notes.moveLine", { ...todo, index: 2, toIndex: 0 }))[0]).toBe(
      "Top task first",
    );
    expect((await run("notes.removeLine", { ...todo, index: 0 })).lines).toHaveLength(2);
    await run("notes.toggleLine", { ...todo, index: 0 });
    expect(texts(await run("notes.clearDone", todo))).toEqual(["Drink some water"]);
  });

  it.each([
    ["notes.setLine", { text: "x" }],
    ["notes.toggleLine", {}],
    ["notes.removeLine", {}],
    ["notes.moveLine", { toIndex: 0 }],
  ])("%s reports an index out of range as not_found", async (name, rest) => {
    const { run } = setup();
    await expect(run(name, { ...todo, index: 3, ...rest })).rejects.toMatchObject({
      code: "not_found",
    });
  });

  it("reports a target position out of range as not_found", async () => {
    const { run } = setup();
    await expect(run("notes.moveLine", { ...todo, index: 0, toIndex: 3 })).rejects.toMatchObject({
      code: "not_found",
    });
  });
});
