// The manifest exchange, the receive rules, the wearer's edits and the clock.
import { afterEach, beforeEach, describe, expect, it } from "vitest";

import { limits } from "@quest3hud/schema/contract";
import { defaultDocuments } from "@quest3hud/schema/documents/kinds";
import type { NoteList } from "@quest3hud/schema/documents/notes";
import type { Profile } from "@quest3hud/schema/documents/profile";
import type { Timer } from "@quest3hud/schema/documents/timer";
import type { SyncDocEntry } from "@quest3hud/schema/link/messages";
import { shippedProfile } from "@quest3hud/schema/shipped";

import { SimulatedHeadset } from "../../src/sim/headset.ts";
import { FakePc, PC_ID } from "./fake-pc.ts";

const HS = "hs_0011223344556677";
let pc: FakePc;
let h: SimulatedHeadset;

beforeEach(async () => {
  pc = await new FakePc().start();
  h = new SimulatedHeadset({ deviceId: HS });
});

afterEach(async () => {
  await h.disconnect();
  await pc.stop();
});

const newer = () => ({ t: Date.now() + 1000, d: PC_ID });
const list = (id: string, name: string, text = "From the PC"): NoteList => ({
  id, name, lines: [{ text, isCheckbox: true, done: false }],
});
const note = (id: string, name: string, rev = newer()): SyncDocEntry => ({ id: `notes/${id}`, rev, body: list(id, name) });
const tombstone = (id: string): SyncDocEntry => ({ id, rev: newer(), deleted: true });
const body = <T>(id: string) => h.get(id)!.body as T;

async function paired(): Promise<void> {
  await h.pairWithUri(pc.uri());
  await h.waitForIdle();
}

describe("the manifest exchange", () => {
  it("sends exactly what the PC lacks", async () => {
    for (const doc of defaultDocuments()) {
      if (doc.id !== "prefs") pc.docs.set(doc.id, { id: doc.id, rev: { t: 0, d: HS }, body: doc.body });
    }
    await paired();
    expect(Object.keys(pc.of("sync.manifest")[0]!.docs)).toHaveLength(5);
    expect(pc.sentDocs().map((d) => d.id)).toEqual(["prefs"]);
    expect(pc.of("sync.done")[0]!.count).toBe(1);
  });

  it("leaves defaults at t = 0 on the first link and stamps the wearer's own content", async () => {
    h.addNoteLine("bench", "Mine");
    h.editProfile("desk", (p) => (p.name = "My desk"));
    await paired();
    const docs = pc.of("sync.manifest")[0]!.docs;
    expect(docs["notes/to-do"]!.t).toBe(0);
    expect(docs["notes/bench"]!.t).toBeGreaterThan(Date.now() - 5000);
    expect(docs["profile/desk"]!.t).toBeGreaterThan(0);
    expect(docs["profile/workbench"]).toBeUndefined();
  });

  it("carries edits made while away", async () => {
    await paired();
    await h.disconnect();
    h.tickLine("to-do", 0);
    pc.received.length = 0;
    for (const doc of defaultDocuments()) pc.docs.set(doc.id, { id: doc.id, rev: { t: 0, d: HS }, body: doc.body });
    await h.connect();
    await h.waitForIdle();
    expect(pc.sentDocs().map((d) => d.id)).toEqual(["notes/to-do"]);
  });
});

describe("receiving", () => {
  beforeEach(paired);

  it("applies a newer document and does not echo it; an older one is ignored", async () => {
    pc.received.length = 0;
    const rev = newer();
    await pc.push(note("bench", "Bench", rev));
    await pc.push(note("bench", "Old name", { t: 5, d: PC_ID }));
    expect(h.get("notes/bench")).toMatchObject({ rev, body: { name: "Bench", lines: [{ text: "From the PC" }] } });
    expect(pc.of("sync.docs")).toEqual([]);
    expect(pc.of("sync.reject")).toEqual([]);
  });

  it("rejects what it cannot take, with a code, and applies the rest", async () => {
    pc.received.length = 0;
    const long = { ...list("long", "Long"), lines: Array(limits.notes.maxLinesPerList + 1).fill(list("x", "x").lines[0]) };
    const seq = await pc.push(
      { id: "notes/long", rev: newer(), body: long },
      { id: "timer", rev: newer(), body: { mode: "countdown" } },
      { id: "notes/a", rev: newer(), body: list("b", "B") },
      { id: "chat/1", rev: newer(), body: {} },
      { id: "profile/Desk", rev: newer(), body: { ...shippedProfile("desk"), id: "Desk" } },
      { id: "notes/future", rev: { t: Date.now() + 3_600_000, d: PC_ID }, body: list("future", "Future") },
      tombstone("prefs"),
      note("good", "Good"),
    );
    const reject = pc.of("sync.reject")[0]!;
    expect(reject.seq).toBe(seq);
    expect(Object.fromEntries(reject.docs.map((d) => [d.id, d.code]))).toEqual({
      "notes/long": "limit", timer: "invalid", "notes/a": "id-mismatch", "chat/1": "unknown-kind",
      "profile/Desk": "conflict", "notes/future": "invalid", prefs: "invalid",
    });
    expect(h.get("notes/good")).toBeDefined();
    expect(h.get("notes/future")).toBeUndefined();
    expect(pc.of("sync.docs")).toEqual([]);
  });

  it("keeps and re-sends what may not be deleted", async () => {
    pc.received.length = 0;
    await pc.push(tombstone("notes/bench"));
    expect(h.get("notes/bench")!.deleted).toBe(true);
    const gone = tombstone("notes/to-do");
    const shipped = tombstone("profile/roam");
    await pc.push(gone, shipped);
    await h.waitForIdle();
    const sent = new Map(pc.sentDocs().map((d) => [d.id, d]));
    expect(sent.get("notes/to-do")!.rev.t).toBeGreaterThan(gone.rev.t);
    expect(sent.get("notes/to-do")!.body).toMatchObject({ name: "To-do" });
    expect(sent.get("profile/roam")!.body).toEqual(shippedProfile("roam"));
    expect(pc.of("sync.reject")).toEqual([]);
  });

  it("renames a clashing list and sends it back", async () => {
    pc.received.length = 0;
    const incoming = note("other", "bench");
    await pc.push(incoming);
    await h.waitForIdle();
    expect(body<NoteList>("notes/other").name).toBe("bench 2");
    const [back] = pc.sentDocs();
    expect(back).toMatchObject({ id: "notes/other", body: { name: "bench 2" }, rev: { d: HS } });
    expect(back!.rev.t).toBeGreaterThan(incoming.rev.t);
  });

  it("keeps its active profile when prefs names one it does not have", async () => {
    pc.received.length = 0;
    const prefs = { ...body<object>("prefs"), activeProfileId: "nowhere", use24Hour: false };
    await pc.push({ id: "prefs", rev: newer(), body: prefs });
    await h.waitForIdle();
    expect(pc.sentDocs()[0]!.body).toMatchObject({ activeProfileId: "workbench", use24Hour: false });
  });
});

describe("the wearer's edits", () => {
  beforeEach(paired);

  it("sends a rename and the profiles naming the list in one message", async () => {
    pc.received.length = 0;
    h.editProfile("desk", (p) => {
      p.groups = [{ id: "g-right", section: "Right", widgets: [{ widget: "notes", options: { list: "to-do" } }] }];
    });
    expect(h.renameList("to-do", "Jobs")).toBe(true);
    await h.waitForIdle();
    const message = pc.of("sync.docs").at(-1)!;
    expect(message.docs.map((d) => d.id)).toContain("notes/to-do");
    const desk = message.docs.find((d) => d.id === "profile/desk")!.body as Profile;
    expect(desk.groups[0]!.widgets[0]!.options["list"]).toBe("Jobs");
  });

  it("makes no revision for a change to nothing, and refuses the last list", async () => {
    expect(h.editNote("bench", () => {})).toBe(false);
    expect(h.deleteList("bench")).toBe(true);
    expect(h.deleteList("to-do")).toBe(false);
    expect(h.deleteProfile("desk")).toBe(false);
  });

  it("removes the oldest scan over the cap with a tombstone", async () => {
    const max = limits.scanCatalog.maxEntries;
    for (let n = 0; n <= max; n++) h.addScan({ id: `s${n}`, label: "x", savedUtcMs: n + 1 });
    await h.waitForIdle();
    expect(h.get("scan/s0")!.deleted).toBe(true);
    expect(h.documents().filter((d) => d.id.startsWith("scan/") && !d.deleted)).toHaveLength(max);
    expect(pc.sentDocs().some((d) => d.id === "scan/s0" && d.deleted)).toBe(true);
  });
});

describe("a revision stamped while the headset's clock was far ahead", () => {
  it("is replaced when the PC's manifest shows the PC would refuse it", async () => {
    let jump = 0;
    h = new SimulatedHeadset({ deviceId: HS, now: () => Date.now() + jump });
    await paired();
    await h.disconnect();
    jump = 3_600_000;
    h.addNoteLine("bench", "Stamped in the future");
    jump = 0;
    pc.received.length = 0;
    await h.connect();
    await h.waitForIdle();
    const sent = pc.sentDocs().find((d) => d.id === "notes/bench")!;
    expect(Math.abs(sent.rev.t - Date.now())).toBeLessThan(5000);
    expect(h.get("notes/bench")!.rev).toEqual(sent.rev);
  });
});

describe("a headset clock that is an hour behind", () => {
  const HOUR = 3_600_000;

  it("measures the offset and speaks link time", async () => {
    h = new SimulatedHeadset({ deviceId: HS, clockSkewMs: -HOUR });
    await paired();
    expect(Math.abs(h.offsetMs - HOUR)).toBeLessThan(500);
    pc.received.length = 0;
    h.timerStart();
    await h.waitForIdle();
    const [sent] = pc.sentDocs();
    expect(Math.abs(sent!.rev.t - Date.now())).toBeLessThan(2000);
    expect(Math.abs((sent!.body as Timer).anchorUtcMs - Date.now())).toBeLessThan(2000);
    expect(Math.abs(body<Timer>("timer").anchorUtcMs - (Date.now() - HOUR))).toBeLessThan(2000);

    const anchor = Date.now();
    await pc.push({ id: "timer", rev: newer(), body: { ...(sent!.body as Timer), anchorUtcMs: anchor } });
    expect(body<Timer>("timer").anchorUtcMs).toBe(anchor - h.offsetMs);
  });

  it("goes on pinging", async () => {
    h = new SimulatedHeadset({ clockSkewMs: -HOUR, pingIntervalMs: 10 });
    await paired();
    await pc.until(() => pc.of("ping").length > 8);
    expect(h.status).toBe("connected");
  });
});
