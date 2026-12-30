// What every DocumentStore must do: run against the in-memory test store and the SQLite one.
import { afterEach, describe, expect, it } from "vitest";
import { defaultDocuments } from "@quest3hud/schema/documents/kinds";
import type { ChangeEvent, DocumentStore } from "../../src/ops/context.ts";
import { createMemoryStore } from "../../src/ops/testing.ts";
import { PC, START, defaultList, list, temporaryStores } from "./fixtures.ts";

const temporary = temporaryStores();
afterEach(() => temporary.cleanUp());

const stores: [string, () => Promise<DocumentStore>][] = [
  [
    "memory",
    async () =>
      createMemoryStore(
        () => temporary.clock.time,
        PC,
        Object.fromEntries(defaultDocuments().map(({ id, body }) => [id, body])),
      ),
  ],
  ["sqlite", async () => (await temporary.open()).documents],
];

describe.each(stores)("%s document store", (_name, make) => {
  async function setUp() {
    const store = await make();
    const events: ChangeEvent[] = [];
    store.onChange((event) => events.push(event));
    return { store, events };
  }

  it("starts with the default documents, untouched", async () => {
    const { store } = await setUp();
    const notes = await store.list("notes");
    expect(notes.map((doc) => doc.id).sort()).toEqual(["notes/bench", "notes/to-do"]);
    expect(notes[0]?.rev).toEqual({ t: 0, d: "" });
    expect((await store.get("timer"))?.rev).toEqual({ t: 0, d: "" });
    expect(await store.list("profile")).toEqual([]);
  });

  it("gives a new edit a revision and one event for the whole commit", async () => {
    const { store, events } = await setUp();
    const ids = await store.commit([
      { id: "notes/a", body: list("a") },
      { id: "notes/b", body: list("b") },
    ]);
    expect(ids).toEqual(["notes/a", "notes/b"]);
    expect((await store.get("notes/a"))?.rev).toEqual({ t: START, d: PC });
    expect((await store.get("notes/a"))?.body).toEqual(list("a"));
    expect(events).toEqual([{ ids, origin: "local" }]);
  });

  it("keeps revisions rising when the clock stands still or goes back", async () => {
    const { store } = await setUp();
    await store.commit([{ id: "notes/a", body: list("a", "one") }]);
    await store.commit([{ id: "notes/a", body: list("a", "two") }]);
    expect((await store.get("notes/a"))?.rev.t).toBe(START + 1);
    temporary.clock.time = START - 5000;
    await store.commit([{ id: "notes/a", body: list("a", "three") }]);
    expect((await store.get("notes/a"))?.rev.t).toBe(START + 2);
  });

  it("gives an unchanged body and a delete of nothing no revision and no event", async () => {
    const { store, events } = await setUp();
    expect(await store.commit([{ id: "notes/bench", body: defaultList() }])).toEqual([]);
    expect(await store.commit([{ id: "notes/none", deleted: true }])).toEqual([]);
    expect((await store.get("notes/bench"))?.rev.t).toBe(0);
    expect(events).toEqual([]);
  });

  it("follows a tombstone's revision when the id is used again", async () => {
    const { store } = await setUp();
    await store.commit([{ id: "notes/a", body: list("a") }]);
    expect(await store.commit([{ id: "notes/a", deleted: true }])).toEqual(["notes/a"]);
    expect(await store.get("notes/a")).toBeNull();
    expect((await store.list("notes")).map((doc) => doc.id)).not.toContain("notes/a");
    expect(await store.commit([{ id: "notes/a", deleted: true }])).toEqual([]);
    await store.commit([{ id: "notes/a", body: list("a") }]);
    expect((await store.get("notes/a"))?.rev.t).toBe(START + 2);
  });

  it("stops telling a listener that left", async () => {
    const { store } = await setUp();
    let calls = 0;
    const leave = store.onChange(() => calls++);
    leave();
    await store.commit([{ id: "notes/a", body: list("a") }]);
    expect(calls).toBe(0);
  });
});
