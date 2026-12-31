import { compareRevisions } from "@quest3hud/schema/link/revisions";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { COALESCE_MS } from "../../src/sync/session.ts";
import { START, list } from "../store/fixtures.ts";
import { link, stores } from "./fixtures.ts";

const PHONE = "ph_8899aabbccddeeff";
const PC_SAME_T = "pc_0000000000000009";

beforeEach(() => vi.useFakeTimers());
afterEach(async () => {
  vi.useRealTimers();
  await stores.cleanUp();
});

const phoneDoc = (id: string, t: number, d: string, text = "From the phone") => ({
  id: `notes/${id}` as const,
  rev: { t, d },
  body: list(id, text),
});

describe("revisions made on the phone", () => {
  it("stores a phone revision unchanged and acknowledges it", async () => {
    const hud = await link();
    await hud.connect();
    hud.clear();
    await hud.docs([phoneDoc("from-phone", START, PHONE)]);

    expect(hud.of("sync.reject")).toEqual([]);
    expect(hud.of("sync.ack")).toHaveLength(1);
    expect(await hud.store.documents.get("notes/from-phone")).toMatchObject({ rev: { t: START, d: PHONE } });
  });

  it("does not send a phone revision back to the headset, even after the coalesce window", async () => {
    const hud = await link();
    await hud.connect();
    hud.clear();
    await hud.docs([phoneDoc("echo", START, PHONE)]);
    expect(hud.sentDocs().map((doc) => doc.id)).not.toContain("notes/echo");

    await vi.advanceTimersByTimeAsync(COALESCE_MS * 2);
    expect(hud.sentDocs().map((doc) => doc.id)).not.toContain("notes/echo");
  });

  it("keeps a stored phone revision over a PC revision with the same time", async () => {
    const hud = await link();
    await hud.connect();
    await hud.docs([phoneDoc("tie", START, PHONE, "phone text")]);
    await hud.docs([phoneDoc("tie", START, PC_SAME_T, "pc text")]);

    expect(await hud.store.documents.get("notes/tie")).toMatchObject({
      rev: { t: START, d: PHONE },
      body: { lines: [{ text: "phone text" }] },
    });
  });

  it("gives a later PC edit a revision greater than the phone's", async () => {
    const hud = await link();
    await hud.connect();
    await hud.docs([phoneDoc("pc-after", START, PHONE)]);
    await hud.store.documents.commit([{ id: "notes/pc-after", body: list("pc-after", "PC edit") }]);

    const pc = (await hud.store.documents.get("notes/pc-after"))!.rev;
    expect(compareRevisions(pc, { t: START, d: PHONE })).toBeGreaterThan(0);
  });
});
