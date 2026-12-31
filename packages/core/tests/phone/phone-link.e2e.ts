// The simulated headset against the real Kotlin phone server (protocol section 12).
// `pnpm test:phone-link`. The tests share one server and one headset and run in order.
import { readFileSync } from "node:fs";
import { afterAll, beforeAll, describe, expect, it } from "vitest";

import { SHIPPED_PROFILE_IDS } from "@quest3hud/schema/contract";
import { documentKinds, parseDocument } from "@quest3hud/schema/documents/kinds";
import type { DocumentBody } from "@quest3hud/schema/documents/kinds";
import type { NoteList } from "@quest3hud/schema/documents/notes";
import type { Prefs } from "@quest3hud/schema/documents/prefs";
import type { Profile } from "@quest3hud/schema/documents/profile";
import type { Timer } from "@quest3hud/schema/documents/timer";
import type { Weather } from "@quest3hud/schema/documents/weather";
import { PREFS_DOC_ID, TIMER_DOC_ID, WEATHER_DOC_ID, parseDocumentId, profileDocId } from "@quest3hud/schema/ids";
import type { SensorsDataMessage } from "@quest3hud/schema/link/messages";

import { RED_JPEG } from "../../src/sim/fixtures.ts";
import { SimulatedHeadset } from "../../src/sim/headset.ts";
import { until } from "../link/fixtures.ts";
import { startPhoneServer } from "./server.ts";
import type { PhoneServer } from "./server.ts";

const HOUR = 3_600_000;
const sleep = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));
const vectors = JSON.parse(
  readFileSync(new URL("../../../schema/vectors/sensors.json", import.meta.url), "utf8"),
) as { data: { valid: { expected: Required<SensorsDataMessage> }[] } };
const scripted = vectors.data.valid[0]!.expected;

let phone: PhoneServer;
let headset: SimulatedHeadset;
const logs: string[] = [];
const received: number[] = [];
let listId: string;
let listDocId: string;
let profileId: string;
let scanDocId: string;

beforeAll(async () => {
  phone = await startPhoneServer();
  // Link time is an hour ahead of the phone's clock: it must adopt `linkMs` or refuse it all.
  headset = new SimulatedHeadset({ clockSkewMs: 120_000, pcOffsetMs: HOUR });
  headset.onLog((line) => logs.push(line));
  headset.onSensors(() => received.push(Date.now()));
});

afterAll(async () => {
  try {
    await headset?.disconnect();
  } finally {
    await phone?.stop();
  }
});

/** A body as the wire carries it: the timer's times are in link time. */
function wireBody(id: string, body: unknown): unknown {
  if (id !== TIMER_DOC_ID) return body;
  const timer = body as Timer;
  const shift = (value: number) => (value === 0 ? 0 : value + headset.offsetMs);
  return { ...timer, anchorUtcMs: shift(timer.anchorUtcMs), alertDueUtcMs: shift(timer.alertDueUtcMs) };
}

/** A body read by the schema, so that the two sides' spellings of one document compare. */
function normalised(id: string, body: unknown): DocumentBody {
  const parsed = parseDocument(id, body);
  if (!parsed.ok) throw new Error(`${id}: ${parsed.code}`);
  return documentKinds[parsed.kind].schema.parse(parsed.body) as DocumentBody;
}

/** The phone holds what the headset holds, revision and body. */
async function expectSame(id: string): Promise<void> {
  const mine = headset.get(id)!;
  const theirs = await phone.get(id);
  expect(theirs, id).toBeDefined();
  expect(theirs!.rev, id).toEqual(mine.rev);
  expect(theirs!.deleted, id).toBe(mine.deleted);
  expect(normalised(id, theirs!.body), id).toEqual(normalised(id, wireBody(id, mine.body)));
}

/** Edits on the phone and waits for the headset to hold exactly that revision and body. */
async function putAndExpect(id: string, change: (body: any) => void): Promise<void> {
  const body = structuredClone(wireBody(id, headset.get(id)!.body));
  change(body);
  const rev = await phone.put(id, body);
  expect(rev.d, id).toBe(headset.pairing()!.pcId);
  expect(Math.abs(rev.t - headset.linkNow()), `${id}: the phone's stamp is in link time`).toBeLessThan(2000);
  await until(() => headset.get(id)!.rev.t === rev.t && headset.get(id)!.rev.d === rev.d);
  expect(normalised(id, wireBody(id, headset.get(id)!.body)), id).toEqual(normalised(id, body));
  await expectSame(id);
}

const noteLines = () => (headset.get(listDocId)!.body as NoteList).lines.map((line) => line.text);

describe("the simulated headset and the Kotlin phone server", () => {
  it("pairs by typed code and sends what was edited before", async () => {
    const list = headset.documents().find((d) => d.id.startsWith("notes/"))!;
    listDocId = list.id;
    listId = parseDocumentId(list.id)!.key!;
    profileId = SHIPPED_PROFILE_IDS[0]!;
    expect(headset.addNoteLine(listId, "before pairing – café ✓")).toBe(true);
    scanDocId = `scan/${headset.addScan({ label: "cup", jpeg: RED_JPEG })}`;

    await headset.pairWithCode("127.0.0.1", phone.port, phone.code);
    await headset.waitForIdle();

    expect(headset.pairing()).toMatchObject({ kind: "phone", pcId: expect.stringMatching(/^ph_[0-9a-f]{16}$/) });
    expect(headset.rejections).toEqual([]);
    await expectSame(listDocId);
    expect(await phone.get(scanDocId)).toBeUndefined();
    expect(logs.some((line) => line.startsWith("picture "))).toBe(false);
  });

  it("carries an edit of every kind from the headset to the phone", async () => {
    const profile = profileDocId(profileId);
    expect(headset.editProfile(profileId, (p) => (p.name = "Renamed on the headset"))).toBe(true);
    expect(headset.addNoteLine(listId, "from the headset")).toBe(true);
    expect(headset.timerStart()).toBe(true);
    expect(headset.setWeather({ unit: "Fahrenheit" })).toBe(true);
    expect(headset.setPrefs({ use24Hour: !(headset.get(PREFS_DOC_ID)!.body as Prefs).use24Hour })).toBe(true);
    await headset.waitForIdle();
    expect(headset.rejections).toEqual([]);
    for (const id of [profile, listDocId, TIMER_DOC_ID, WEATHER_DOC_ID, PREFS_DOC_ID]) await expectSame(id);
  });

  it("carries an edit of every kind from the phone to the headset", async () => {
    await putAndExpect(profileDocId(profileId), (p: Profile) => (p.name = "Renamed on the phone"));
    await putAndExpect(listDocId, (list: NoteList) =>
      list.lines.push({ text: "from the phone – naïve ✓", isCheckbox: true, done: true }),
    );
    await putAndExpect(TIMER_DOC_ID, (timer: Timer) => (timer.label = "Tea"));
    await putAndExpect(WEATHER_DOC_ID, (weather: Weather) =>
      Object.assign(weather, { placeName: "Test town", latitude: 10.5, longitude: -20.25, hasLocation: true }),
    );
    await putAndExpect(PREFS_DOC_ID, (prefs: Prefs) => (prefs.soundEnabled = !prefs.soundEnabled));
    expect(headset.rejections).toEqual([]);
    expect(headset.status).toBe("connected");
  });

  it("resumes and merges what each side edited while apart", async () => {
    await headset.disconnect();
    expect(headset.setPrefs({ brightRoom: !(headset.get(PREFS_DOC_ID)!.body as Prefs).brightRoom })).toBe(true);
    const weather = structuredClone(headset.get(WEATHER_DOC_ID)!.body as Weather);
    weather.placeName = "Elsewhere";
    const rev = await phone.put(WEATHER_DOC_ID, weather);

    await headset.connect();
    await headset.waitForIdle();
    expect(logs).toContain("link: connected (resume)");
    await until(() => headset.get(WEATHER_DOC_ID)!.rev.t === rev.t);
    expect((headset.get(WEATHER_DOC_ID)!.body as Weather).placeName).toBe("Elsewhere");
    await expectSame(WEATHER_DOC_ID);
    await expectSame(PREFS_DOC_ID);
    expect(headset.rejections).toEqual([]);
  });

  it("has a scan refused as an unserved kind, and keeps the link", async () => {
    const scan = headset.get(scanDocId)!;
    headset.sendRaw({ type: "sync.docs", seq: 9002, docs: [{ id: scan.id, rev: scan.rev, body: scan.body! }] });
    await until(() => headset.rejections.length > 0);
    expect(headset.rejections.splice(0)).toMatchObject([{ id: scanDocId, code: "unknown-kind" }]);
    expect(await phone.get(scanDocId)).toBeUndefined();
    expect(headset.status).toBe("connected");
    expect(headset.addNoteLine(listId, "after the refusal")).toBe(true);
    await headset.waitForIdle();
    await expectSame(listDocId);
    expect(noteLines()).toContain("after the refusal");
  });

  it("sends the subscribed sensor groups, once a second, only while asked", async () => {
    await sleep(2500);
    expect(headset.sensors).toEqual([]);

    headset.subscribeSensors(["battery", "location"]);
    await until(() => headset.sensors.length > 0);
    const first = headset.sensors[0]!;
    const fixMs = first.location!.fixMs!;
    expect(first).toEqual({
      type: "sensors.data",
      v: 1,
      atMs: first.atMs,
      location: { ...scripted.location, fixMs },
      battery: scripted.battery,
    });
    // The phone's own clock, not link time.
    expect(Math.abs(first.atMs - Date.now())).toBeLessThan(2000);
    expect(first.atMs - fixMs).toBeGreaterThanOrEqual(0);

    await until(() => headset.sensors.length >= 4, 6000);
    expect((received[3]! - received[0]!) / 3).toBeGreaterThanOrEqual(900);

    headset.subscribeSensors([]);
    await sleep(1500);
    const count = headset.sensors.length;
    await sleep(2500);
    expect(headset.sensors).toHaveLength(count);
  });

  it("sends sensors.align after a heading", async () => {
    headset.subscribeSensors(["battery"]);
    const before = headset.sensors.length;
    await until(() => headset.sensors.length > before);
    expect(headset.aligns).toEqual([]);
    await phone.align();
    await until(() => headset.aligns.length === 1);
    // Already there when the press arrives, though it was never asked for.
    expect(headset.sensors.slice(before).some((m) => m.heading?.trueDeg === scripted.heading.trueDeg)).toBe(true);
    await sleep(1500);
    expect(headset.aligns).toHaveLength(1);
    expect(headset.status).toBe("connected");
  });

  it("refuses a second headset and keeps the first", async () => {
    const other = new SimulatedHeadset();
    try {
      await expect(other.pairWithCode("127.0.0.1", phone.port, phone.code)).rejects.toMatchObject({ problem: "pairing-closed" });
      expect(other.problem).toBeDefined();
      expect(other.pairing()).toBeUndefined();
    } finally {
      await other.disconnect();
    }
    expect(headset.status).toBe("connected");
    expect(headset.addNoteLine(listId, "still here")).toBe(true);
    await headset.waitForIdle();
    await expectSame(listDocId);
  });
});
