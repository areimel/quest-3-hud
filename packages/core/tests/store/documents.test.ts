import { afterEach, describe, expect, it } from "vitest";
import {
  MAX_FUTURE_SKEW_MS,
  TOMBSTONE_LIMIT,
  TOMBSTONE_TTL_MS,
} from "@quest3hud/schema/link/revisions";
import { defaultProfile } from "@quest3hud/schema/documents/profile";
import type { ChangeEvent } from "../../src/ops/context.ts";
import { HS, PC, START, jpeg, list, scan, temporaryStores } from "./fixtures.ts";

const temporary = temporaryStores();
afterEach(() => temporary.cleanUp());

async function setUp() {
  const store = await temporary.open();
  const events: ChangeEvent[] = [];
  store.documents.onChange((event) => events.push(event));
  return { store, documents: store.documents, events };
}

const rev = (t: number) => ({ t, d: HS });

describe("commit", () => {
  it("writes nothing and tells nobody when one change fails", async () => {
    const { documents, events } = await setUp();
    const bad = { ...list("b"), lines: "none" };
    await expect(
      documents.commit([
        { id: "notes/a", body: list("a") },
        { id: "notes/b", body: bad },
      ]),
    ).rejects.toMatchObject({ code: "invalid" });
    expect(await documents.get("notes/a")).toBeNull();
    expect(events).toEqual([]);
    expect(await documents.commit([{ id: "notes/a", body: list("a") }])).toEqual(["notes/a"]);
  });

  it("refuses deletes and ids that are not allowed", async () => {
    const { documents } = await setUp();
    await expect(documents.commit([{ id: "timer", deleted: true }])).rejects.toMatchObject({
      code: "invalid",
    });
    await expect(documents.commit([{ id: "profile/desk", deleted: true }])).rejects.toMatchObject({
      code: "refused",
    });
    const body = defaultProfile("Desk", "Desk");
    await expect(documents.commit([{ id: "profile/Desk", body }])).rejects.toMatchObject({
      code: "conflict",
    });
  });

  it("does not make an edit of the same body in another key order", async () => {
    const { documents } = await setUp();
    await documents.applyRemote([{ id: "notes/a", rev: rev(5), body: list("a") }]);
    const { id, name, lines } = list("a");
    expect(await documents.commit([{ id: "notes/a", body: { lines, name, id } }])).toEqual([]);
  });
});

describe("manifest and sending", () => {
  it("lists edits and tombstones but no untouched content", async () => {
    const { documents } = await setUp();
    expect(await documents.manifest()).toEqual({});
    await documents.commit([{ id: "notes/a", body: list("a") }]);
    await documents.commit([{ id: "notes/bench", deleted: true }]);
    expect(await documents.manifest()).toEqual({
      "notes/a": { revision: { t: START, d: PC }, deleted: false },
      "notes/bench": { revision: { t: START, d: PC }, deleted: true },
    });
    const sent = await documents.readForSend(["notes/bench", "timer", "notes/a", "notes/x"]);
    expect(sent).toEqual([
      { id: "notes/a", rev: { t: START, d: PC }, body: list("a") },
      { id: "notes/bench", rev: { t: START, d: PC }, deleted: true },
    ]);
  });

  it("forgets tombstones after 90 days and beyond the cap", async () => {
    const { documents } = await setUp();
    await documents.applyRemote(
      Array.from({ length: TOMBSTONE_LIMIT + 2 }, (_, i) => ({
        id: `scan/s${i}`,
        rev: rev(START - 2000 + i),
        deleted: true,
      })),
    );
    const kept = Object.keys(await documents.manifest());
    expect(kept).toHaveLength(TOMBSTONE_LIMIT);
    expect(kept).not.toContain("scan/s0");
    expect(kept).not.toContain("scan/s1");
    temporary.clock.time = START + TOMBSTONE_TTL_MS;
    expect(await documents.manifest()).toEqual({});
  });
});

describe("a manifest against the headset's", () => {
  const HOUR = 3_600_000;
  const held = (t: number, d: string) => ({ revision: { t, d }, deleted: false });

  it("stamps future revisions the headset would refuse again, tombstones included", async () => {
    const { documents, events } = await setUp();
    await documents.commit([{ id: "notes/own", body: list("own") }]);
    temporary.clock.time = START + HOUR;
    await documents.commit([
      { id: "notes/a", body: list("a") },
      { id: "notes/b", body: list("b") },
      { id: "notes/bench", deleted: true },
    ]);
    temporary.clock.time = START;
    events.length = 0;

    const manifest = await documents.manifest({ "notes/b": held(START + 3, HS), "notes/bench": held(0, HS) });
    expect(manifest).toEqual({
      "notes/own": { revision: { t: START, d: PC }, deleted: false },
      "notes/a": { revision: { t: START, d: PC }, deleted: false },
      "notes/b": { revision: { t: START + 4, d: PC }, deleted: false },
      "notes/bench": { revision: { t: START, d: PC }, deleted: true },
    });
    expect(await documents.get("notes/b")).toMatchObject({ rev: { t: START + 4, d: PC }, body: list("b") });
    expect(await documents.readForSend(["notes/bench"])).toEqual([
      { id: "notes/bench", rev: { t: START, d: PC }, deleted: true },
    ]);
    expect(events).toEqual([]);
  });

  it("leaves a future revision the headset holds or has gone past", async () => {
    const { documents } = await setUp();
    temporary.clock.time = START + HOUR;
    await documents.commit([
      { id: "notes/a", body: list("a") },
      { id: "notes/b", body: list("b") },
    ]);
    temporary.clock.time = START;
    const manifest = await documents.manifest({
      "notes/a": held(START + HOUR, PC),
      "notes/b": held(START + HOUR + 1, HS),
    });
    expect(manifest["notes/a"]?.revision).toEqual({ t: START + HOUR, d: PC });
    expect(manifest["notes/b"]?.revision).toEqual({ t: START + HOUR, d: PC });

    // The next edit from either side still gets through.
    const [result] = await documents.applyRemote([
      { id: "notes/b", rev: rev(START + HOUR + 1), body: list("b", "newer") },
    ]);
    expect(result?.outcome).toBe("applied");
  });
});

describe("applyRemote", () => {
  it("stores the revision as received and emits one remote event", async () => {
    const { documents, events } = await setUp();
    const results = await documents.applyRemote([
      { id: "notes/a", rev: rev(7), body: list("a") },
      { id: "notes/bench", rev: { t: 0, d: HS }, body: list("bench") },
    ]);
    expect(results.map((r) => r.outcome)).toEqual(["applied", "applied"]);
    expect((await documents.get("notes/a"))?.rev).toEqual(rev(7));
    expect((await documents.get("notes/bench"))?.rev).toEqual({ t: 0, d: HS });
    expect(events).toEqual([{ ids: ["notes/a", "notes/bench"], origin: "remote" }]);
  });

  it("ignores what is not newer", async () => {
    const { documents, events } = await setUp();
    await documents.commit([{ id: "notes/a", body: list("a", "mine") }]);
    events.length = 0;
    const [result] = await documents.applyRemote([{ id: "notes/a", rev: rev(5), body: list("a") }]);
    expect(result?.outcome).toBe("ignored");
    expect(events).toEqual([]);
  });

  it("rejects bad documents and applies the rest", async () => {
    const { documents } = await setUp();
    const results = await documents.applyRemote([
      { id: "notes/a", rev: rev(5), body: list("a") },
      { id: "notes/b", rev: rev(5), body: list("other") },
      { id: "notes/c", rev: rev(5), body: { id: "c" } },
      { id: "thing/d", rev: rev(5), body: {} },
      { id: "timer", rev: rev(5), deleted: true },
      { id: "notes/e", rev: { t: 1, d: "nobody" }, body: list("e") },
      { id: "profile/DESK", rev: rev(5), body: defaultProfile("DESK", "Desk") },
    ]);
    const codes = Object.fromEntries(
      results.map((r) => [r.id, r.outcome === "rejected" ? r.code : r.outcome]),
    );
    expect(codes).toEqual({
      "notes/a": "applied",
      "notes/b": "id-mismatch",
      "notes/c": "invalid",
      "thing/d": "unknown-kind",
      timer: "invalid",
      "notes/e": "invalid",
      "profile/DESK": "conflict",
    });
    expect(await documents.get("notes/c")).toBeNull();
    expect(await documents.get("notes/a")).not.toBeNull();
  });

  it("rejects a revision far ahead of link time and does not store it", async () => {
    const { documents, events } = await setUp();
    const far = rev(START + MAX_FUTURE_SKEW_MS + 1);
    const results = await documents.applyRemote([
      { id: "notes/a", rev: far, body: list("a") },
      { id: "notes/bench", rev: far, deleted: true },
    ]);
    expect(results).toMatchObject([
      { outcome: "rejected", code: "invalid" },
      { outcome: "rejected", code: "invalid" },
    ]);
    expect(await documents.get("notes/a")).toBeNull();
    expect((await documents.get("notes/bench"))?.rev).toEqual({ t: 0, d: "" });
    expect(await documents.manifest()).toEqual({});
    expect(events).toEqual([]);
    const edge = { id: "notes/a", rev: rev(START + MAX_FUTURE_SKEW_MS), body: list("a") };
    expect((await documents.applyRemote([edge]))[0]?.outcome).toBe("applied");
  });

  it("keeps the last note list and sends it back with a newer revision", async () => {
    const { documents, events } = await setUp();
    await documents.commit([{ id: "notes/to-do", deleted: true }]);
    events.length = 0;
    const [result] = await documents.applyRemote([
      { id: "notes/bench", rev: rev(START + 9), deleted: true },
    ]);
    expect(result).toEqual({ id: "notes/bench", rev: { t: START + 10, d: PC }, outcome: "kept" });
    expect((await documents.get("notes/bench"))?.rev).toEqual({ t: START + 10, d: PC });
    expect(events).toEqual([{ ids: ["notes/bench"], origin: "local" }]);
  });

  it("drops untouched note lists once another list has arrived", async () => {
    const { documents } = await setUp();
    expect(await documents.dropPlaceholderNoteLists()).toEqual([]);
    await documents.applyRemote([{ id: "notes/a", rev: rev(5), body: list("a") }]);
    expect((await documents.dropPlaceholderNoteLists()).sort()).toEqual([
      "notes/bench",
      "notes/to-do",
    ]);
    expect((await documents.list("notes")).map((doc) => doc.id)).toEqual(["notes/a"]);
    expect(Object.keys(await documents.manifest())).toEqual(["notes/a"]);
  });

  it("keeps the picture of a scan whose older tombstone in the same message was ignored", async () => {
    const { store, documents } = await setUp();
    await documents.applyRemote([{ id: "scan/one", rev: rev(5), body: scan("one") }]);
    await store.pictures.write("one", jpeg());
    const results = await documents.applyRemote([
      { id: "scan/one", rev: rev(12), body: scan("one") },
      { id: "scan/one", rev: rev(11), deleted: true },
    ]);
    expect(results.map((r) => r.outcome)).toEqual(["applied", "ignored"]);
    expect(await store.pictures.path("one")).not.toBeNull();
  });

  it("keeps a scan's picture metadata when a winning edit arrives without it", async () => {
    const { documents } = await setUp();
    const picture = { sha256: "a".repeat(64), bytes: 10 };
    await documents.applyRemote([{ id: "scan/one", rev: rev(5), body: { ...scan("one"), picture } }]);
    const [result] = await documents.applyRemote([
      { id: "scan/one", rev: rev(6), body: { ...scan("one"), notes: "Drawer" } },
    ]);
    expect(result?.outcome).toBe("applied");
    expect(await documents.get("scan/one")).toMatchObject({
      rev: rev(6),
      body: { notes: "Drawer", picture },
    });
  });

  it("brings no picture metadata back from a deleted scan", async () => {
    const { documents } = await setUp();
    const picture = { sha256: "a".repeat(64), bytes: 10 };
    await documents.applyRemote([{ id: "scan/one", rev: rev(5), body: { ...scan("one"), picture } }]);
    await documents.applyRemote([{ id: "scan/one", rev: rev(6), deleted: true }]);
    await documents.applyRemote([{ id: "scan/one", rev: rev(7), body: scan("one") }]);
    expect((await documents.get("scan/one"))?.body).not.toHaveProperty("picture");
  });

  it("removes a deleted scan's picture, for a local and a remote delete", async () => {
    const { store, documents } = await setUp();
    for (const id of ["one", "two"]) {
      await documents.applyRemote([{ id: `scan/${id}`, rev: rev(5), body: scan(id) }]);
      await store.pictures.write(id, jpeg());
    }
    await documents.commit([{ id: "scan/one", deleted: true }]);
    await documents.applyRemote([{ id: "scan/two", rev: rev(6), deleted: true }]);
    expect(await store.pictures.path("one")).toBeNull();
    expect(await store.pictures.path("two")).toBeNull();
  });
});
