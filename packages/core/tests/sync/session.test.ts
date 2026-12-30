import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { COALESCE_MS } from "../../src/sync/session.ts";
import { START, list, scan } from "../store/fixtures.ts";
import { link, listDoc, rev, stores } from "./fixtures.ts";

beforeEach(() => vi.useFakeTimers());
afterEach(async () => {
  vi.useRealTimers();
  await stores.cleanUp();
});

const listIds = async (hud: Awaited<ReturnType<typeof link>>) =>
  (await hud.store.documents.list("notes")).map((doc) => doc.id).sort();

describe("connecting", () => {
  it("sends each way exactly what the other side lacks or holds older", async () => {
    const hud = await link();
    await hud.store.documents.commit([
      { id: "notes/only-pc", body: list("only-pc") },
      { id: "notes/pc-newer", body: list("pc-newer") },
      { id: "notes/hs-newer", body: list("hs-newer") },
      { id: "notes/gone", body: list("gone") },
    ]);
    await hud.store.documents.commit([{ id: "notes/gone", deleted: true }]);
    await hud.connect(
      { "notes/pc-newer": rev(START - 1), "notes/hs-newer": rev(START + 5), "notes/gone": rev(START - 1) },
      [listDoc("hs-newer", START + 5), listDoc("only-hs", START)],
    );

    expect(hud.sent.map((m) => m.type)).toEqual(
      ["sync.manifest", "sync.docs", "sync.done", "sync.ack"],
    );
    expect(Object.keys(hud.of("sync.manifest")[0]!.docs).sort()).toEqual(
      ["notes/gone", "notes/hs-newer", "notes/only-pc", "notes/pc-newer"],
    );
    expect(hud.sentDocs().map((doc) => [doc.id, doc.deleted === true])).toEqual([
      ["notes/only-pc", false],
      ["notes/pc-newer", false],
      ["notes/gone", true],
    ]);
    expect(hud.of("sync.done")[0]!.count).toBe(3);
    expect((await hud.store.documents.get("notes/hs-newer"))?.rev).toEqual(rev(START + 5));

    await vi.advanceTimersByTimeAsync(COALESCE_MS * 2);
    expect(hud.of("sync.docs")).toHaveLength(1);
  });

  it("sends an edit made with a wrong clock under a revision the headset accepts", async () => {
    const hud = await link();
    stores.clock.time = START + 3_600_000;
    await hud.store.documents.commit([
      { id: "notes/refused", body: list("refused") },
      { id: "notes/shared", body: list("shared") },
    ]);
    const shared = (await hud.store.documents.get("notes/shared"))!.rev;
    stores.clock.time = START;
    await hud.connect({ "notes/refused": rev(START - 1), "notes/shared": shared });

    expect(hud.sentDocs().map((doc) => [doc.id, doc.rev.t])).toEqual([["notes/refused", START]]);
    expect(hud.of("sync.manifest")[0]!.docs["notes/refused"]!.t).toBe(START);
    expect(hud.of("sync.manifest")[0]!.docs["notes/shared"]).toEqual(shared);
  });

  it("drops the placeholder lists once, after the first complete sync", async () => {
    const hud = await link();
    const placeholders = await listIds(hud);
    expect(placeholders.length).toBeGreaterThan(0);
    const spy = vi.spyOn(hud.store.documents, "dropPlaceholderNoteLists");
    await hud.receive({ type: "sync.manifest", docs: {} });
    await hud.docs([listDoc("shed", START)]);
    expect(await listIds(hud)).toEqual([...placeholders, "notes/shed"].sort());
    await hud.receive({ type: "sync.done", count: 1 });
    await hud.receive({ type: "sync.done", count: 1 });
    expect(await listIds(hud)).toEqual(["notes/shed"]);
    expect(spy).toHaveBeenCalledTimes(1);
    expect(hud.sentDocs()).toEqual([]);
  });

  it("splits 120 documents into three messages", async () => {
    const hud = await link();
    await hud.store.documents.commit(
      Array.from({ length: 120 }, (_, i) => ({ id: `notes/n${i}` as const, body: list(`n${i}`) })),
    );
    await hud.connect();
    expect(hud.of("sync.docs").map((m) => [m.seq, m.docs.length])).toEqual([[1, 50], [2, 50], [3, 20]]);
    expect(hud.of("sync.done")[0]!.count).toBe(120);
  });

  it("asks for the pictures it lacks", async () => {
    const hud = await link();
    const body = { ...scan("abc"), picture: { sha256: "a".repeat(64), bytes: 10 } };
    await hud.connect({}, [{ id: "scan/abc", rev: rev(START), body }]);
    expect(hud.of("pictures.want")).toEqual([{ type: "pictures.want", ids: ["abc"] }]);

    hud.clear();
    await hud.docs([{ id: "scan/def", rev: rev(START), body: { ...body, id: "def" } }]);
    expect(hud.of("pictures.want")).toEqual([{ type: "pictures.want", ids: ["def"] }]);
  });
});

describe("receiving", () => {
  it("applies a newer document without echoing it, and only acks an older one", async () => {
    const hud = await link();
    await hud.connect();
    hud.clear();
    await hud.docs([listDoc("bench", START, "new")]);
    await hud.docs([listDoc("bench", START - 10, "old")]);
    await vi.advanceTimersByTimeAsync(COALESCE_MS * 2);
    expect(hud.sent.map((m) => m.type)).toEqual(["sync.ack", "sync.ack"]);
    expect(await hud.store.documents.get("notes/bench")).toMatchObject({
      rev: rev(START),
      body: { lines: [{ text: "new" }] },
    });
  });

  it("rejects bad documents, applies the rest, then acks", async () => {
    const hud = await link();
    await hud.connect();
    hud.clear();
    await hud.docs([
      { id: "notes/bad", rev: rev(START), body: { id: "bad" } },
      listDoc("late", START + 3_600_000),
      { id: "mystery/x", rev: rev(START), body: {} },
      listDoc("good", START),
    ]);
    expect(hud.sent.map((m) => m.type)).toEqual(["sync.reject", "sync.ack"]);
    const reject = hud.of("sync.reject")[0]!;
    expect(reject.docs.map((d) => [d.id, d.code]).sort()).toEqual([
      ["mystery/x", "unknown-kind"],
      ["notes/bad", "invalid"],
      ["notes/late", "invalid"],
    ]);
    expect(await hud.store.documents.get("notes/good")).not.toBeNull();
    expect(await hud.store.documents.get("notes/late")).toBeNull();
    expect(hud.closed).toEqual([]);
  });

  it("sends a refused delete back with a newer revision", async () => {
    const hud = await link();
    await hud.connect({}, [listDoc("only", START)]);
    hud.clear();
    await hud.docs([{ id: "notes/only", rev: rev(START + 1), deleted: true }]);
    await vi.advanceTimersByTimeAsync(COALESCE_MS);
    const [doc] = hud.sentDocs();
    expect(doc).toMatchObject({ id: "notes/only", body: { id: "only" } });
    expect(doc!.rev.t).toBeGreaterThan(START + 1);
  });

  it("answers ping at once with the PC's clock", async () => {
    const hud = await link();
    await hud.receive({ type: "ping", sentMs: 5 });
    expect(hud.sent).toEqual([{ type: "pong", sentMs: 5, pcMs: START }]);
  });

  it("ignores unknown types and closes on a broken message", async () => {
    const hud = await link();
    await hud.receive({ type: "future.thing", x: 1 });
    expect(hud.closed).toEqual([]);
    await hud.receive({ type: "sync.ack" });
    expect(hud.of("error")[0]).toMatchObject({ code: "bad-message" });
    expect(hud.closed).toEqual([{ code: 4400, reason: "bad-message" }]);
  });

  it("hands on unpair and closes with 4410", async () => {
    const hud = await link();
    await hud.receive({ type: "unpair" });
    expect(hud.onUnpair).toHaveBeenCalledOnce();
    expect(hud.closed.map((c) => c.code)).toEqual([4410]);
    expect(hud.sent).toEqual([]);
  });
});

describe("live changes", () => {
  it("sends local commits of one window as one message", async () => {
    const hud = await link();
    await hud.connect();
    hud.clear();
    await hud.store.documents.commit([{ id: "notes/a", body: list("a") }]);
    await vi.advanceTimersByTimeAsync(COALESCE_MS - 50);
    await hud.store.documents.commit([{ id: "notes/b", body: list("b") }]);
    await hud.store.documents.commit([{ id: "notes/a", body: list("a", "again") }]);
    await vi.advanceTimersByTimeAsync(COALESCE_MS - 1);
    expect(hud.sent).toEqual([]);
    await vi.advanceTimersByTimeAsync(1);
    expect(hud.of("sync.docs")).toHaveLength(1);
    expect(hud.sentDocs().map((d) => d.id)).toEqual(["notes/a", "notes/b"]);
  });

  it("does not repeat a revision the headset refused, and reports it", async () => {
    const hud = await link();
    await hud.connect();
    await hud.store.documents.commit([{ id: "notes/a", body: list("a") }]);
    await vi.advanceTimersByTimeAsync(COALESCE_MS);
    const [sent] = hud.sentDocs();
    await hud.receive({
      type: "sync.reject",
      seq: 1,
      docs: [{ id: sent!.id, rev: sent!.rev, code: "limit", message: "lines: more than 30" }],
    });
    await hud.receive({ type: "sync.ack", seq: 1 });
    expect(hud.statuses.at(-1)).toEqual({
      phase: "live",
      lastSyncMs: START,
      rejected: [{ id: "notes/a", code: "limit", message: "lines: more than 30" }],
    });

    await hud.store.documents.commit([{ id: "notes/a", body: list("a", "fixed") }]);
    await vi.advanceTimersByTimeAsync(COALESCE_MS);
    expect(hud.statuses.at(-1)!.rejected).toEqual([]);
  });

  it("forgets a refusal once a newer version from the headset is applied", async () => {
    const hud = await link();
    await hud.connect();
    await hud.store.documents.commit([{ id: "notes/a", body: list("a") }]);
    await vi.advanceTimersByTimeAsync(COALESCE_MS);
    const [sent] = hud.sentDocs();
    await hud.receive({
      type: "sync.reject",
      seq: 1,
      docs: [{ id: sent!.id, rev: sent!.rev, code: "limit", message: "lines: more than 30" }],
    });
    await hud.receive({ type: "sync.ack", seq: 1 });
    expect(hud.statuses.at(-1)!.rejected).toHaveLength(1);

    await hud.docs([listDoc("a", START - 10)]);
    expect(hud.statuses.at(-1)!.rejected).toHaveLength(1);
    await hud.docs([listDoc("a", START + 10)]);
    expect(hud.statuses.at(-1)!.rejected).toEqual([]);
  });

  it("goes from syncing to live", async () => {
    const hud = await link();
    expect(hud.statuses).toEqual([{ phase: "syncing", lastSyncMs: null, rejected: [] }]);
    await hud.connect();
    expect(hud.statuses.at(-1)).toMatchObject({ phase: "live", lastSyncMs: START });
  });
});

describe("deadlines", () => {
  it("closes with 4408 when an ack does not arrive in 30 s", async () => {
    const hud = await link();
    await hud.connect();
    await hud.store.documents.commit([{ id: "notes/a", body: list("a") }]);
    await vi.advanceTimersByTimeAsync(COALESCE_MS + 29_999);
    expect(hud.closed).toEqual([]);
    await vi.advanceTimersByTimeAsync(1);
    expect(hud.closed).toEqual([{ code: 4408, reason: "timeout" }]);
  });

  it("closes after 45 s of silence", async () => {
    const hud = await link();
    await vi.advanceTimersByTimeAsync(30_000);
    await hud.receive({ type: "ping", sentMs: 1 });
    await vi.advanceTimersByTimeAsync(44_999);
    expect(hud.closed).toEqual([]);
    await vi.advanceTimersByTimeAsync(1);
    expect(hud.closed.map((c) => c.code)).toEqual([4408]);
  });

  it("does nothing after dispose", async () => {
    const hud = await link();
    await hud.connect();
    hud.clear();
    hud.session.dispose();
    await hud.store.documents.commit([{ id: "notes/a", body: list("a") }]);
    await vi.advanceTimersByTimeAsync(120_000);
    await hud.receive({ type: "ping", sentMs: 1 });
    expect(hud.sent).toEqual([]);
    expect(hud.closed).toEqual([]);
    expect(vi.getTimerCount()).toBe(0);
  });
});
