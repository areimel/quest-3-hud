// The simulated headset against a phone server (protocol section 12).
import { afterEach, beforeEach, describe, expect, it } from "vitest";

import { PHONE_DOCUMENT_KINDS } from "@quest3hud/schema/contract";
import type { SensorsDataMessage } from "@quest3hud/schema/link/messages";
import { formatCode } from "@quest3hud/schema/link/pairUri";

import { RED_JPEG } from "../../src/sim/fixtures.ts";
import { SimulatedHeadset } from "../../src/sim/headset.ts";
import type { HeadsetOptions } from "../../src/sim/headset.ts";
import { FakePc, PHONE_ID } from "./fake-pc.ts";

const HOUR = 3_600_000;
const LATITUDE = 12.3456789;
const reading: SensorsDataMessage = { type: "sensors.data", v: 1, atMs: 1000, location: { lat: LATITUDE, lon: 1 } };

let phone: FakePc;
let headsets: SimulatedHeadset[] = [];
let logs: string[] = [];

function headset(options: HeadsetOptions = {}): SimulatedHeadset {
  const made = new SimulatedHeadset(options);
  made.onLog((line) => logs.push(line));
  headsets.push(made);
  return made;
}

async function paired(options: HeadsetOptions = {}): Promise<SimulatedHeadset> {
  const h = headset(options);
  await h.pairWithUri(phone.uri());
  await h.waitForIdle();
  return h;
}

/** Waits until the headset has handled everything the phone sent before this. */
const settle = () => phone.push();

beforeEach(async () => {
  phone = await new FakePc({ kind: "phone" }).start();
  headsets = [];
  logs = [];
});

afterEach(async () => {
  for (const each of headsets) await each.disconnect();
  await phone.stop();
});

describe("a phone pairing", () => {
  it.each([
    ["the QR link", (h: SimulatedHeadset) => h.pairWithUri(phone.uri())],
    ["a typed code", (h: SimulatedHeadset) => h.pairWithCode("127.0.0.1", phone.port, formatCode(phone.code))],
  ])("works by %s, resumes, and leaves the Scan server alone", async (_, pair) => {
    const h = headset();
    const before = h.describerSettings();
    await pair(h);
    await h.waitForIdle();
    expect(h.pairing()).toMatchObject({ kind: "phone", pcId: PHONE_ID });
    await h.disconnect();
    await h.connect();
    await h.waitForIdle();
    expect(logs).toContain("link: connected (resume)");
    expect(h.describerSettings()).toEqual(before);
    await h.forget();
    expect(h.describerSettings()).toEqual(before);
  });
});

describe("served kinds", () => {
  it("leaves a scan out and sends a note edit", async () => {
    const h = headset();
    const scanId = h.addScan({ label: "cup", jpeg: RED_JPEG });
    await h.pairWithUri(phone.uri());
    await h.waitForIdle();
    const list = h.documents().find((d) => d.id.startsWith("notes/"))!;
    expect(h.addNoteLine(list.id.slice("notes/".length), "milk")).toBe(true);
    h.addScan({ label: "pen" });
    phone.send({ type: "pictures.want", ids: [scanId] });
    await h.waitForIdle();
    await settle();

    const ids = Object.keys(phone.of("sync.manifest")[0]!.docs);
    expect(ids.length).toBeGreaterThan(0);
    for (const id of [...ids, ...phone.sentDocs().map((d) => d.id)]) {
      expect(PHONE_DOCUMENT_KINDS).toContain(id.split("/")[0]);
    }
    expect(phone.sentDocs().map((d) => d.id)).toContain(list.id);
    expect(logs.some((line) => line.startsWith("picture "))).toBe(false);
  });

  it("rejects a scan from the phone and keeps the link", async () => {
    const h = await paired();
    await phone.push({ id: "scan/abc", rev: { t: Date.now(), d: PHONE_ID }, body: { junk: true } });
    expect(phone.of("sync.reject")[0]!.docs).toMatchObject([{ id: "scan/abc", code: "unknown-kind" }]);
    expect(h.status).toBe("connected");
    expect(h.get("scan/abc")).toBeUndefined();
  });
});

describe("link time", () => {
  it("sends no linkMs without a PC's offset", async () => {
    await paired({ pingIntervalMs: 10 });
    await phone.until(() => phone.of("ping").length > 8);
    expect(phone.of("ping").every((ping) => ping.linkMs === undefined)).toBe(true);
  });

  it("sends the PC's time on every ping and keeps it", async () => {
    const h = await paired({ pcOffsetMs: HOUR, pingIntervalMs: 10 });
    await phone.until(() => phone.of("ping").length > 8);
    for (const ping of phone.of("ping")) expect(ping.linkMs! - ping.sentMs).toBe(HOUR);
    expect(h.offsetMs).toBe(HOUR);
    const before = Date.now() + HOUR;
    expect(h.setWeather({ unit: "Fahrenheit" })).toBe(true);
    expect(h.get("weather")!.rev.t).toBeGreaterThanOrEqual(before);
  });
});

describe("sensors", () => {
  it("subscribes and receives data and align presses", async () => {
    const h = await paired();
    const heard: SensorsDataMessage[] = [];
    h.onSensors((message) => heard.push(message));
    phone.send(reading);
    await settle();
    expect(h.sensors).toEqual([]);

    h.subscribeSensors(["location"], "slow");
    await phone.until(() => phone.subscription !== undefined);
    expect(phone.subscription).toEqual({ type: "sensors.sub", groups: ["location"], locationRate: "slow" });
    phone.send(reading);
    phone.send({ type: "sensors.align", atMs: 5 });
    await settle();
    expect(h.sensors).toEqual([reading]);
    expect(heard).toEqual([reading]);
    expect(h.aligns).toEqual([5]);
    expect(logs.join("\n")).not.toContain(String(LATITUDE));
  });

  it("drops a malformed message and keeps the link", async () => {
    const h = await paired();
    h.subscribeSensors(["location"]);
    phone.sendText(JSON.stringify({ ...reading, location: { lat: LATITUDE } }));
    phone.sendText(JSON.stringify({ type: "sensors.align", atMs: -LATITUDE }));
    await settle();
    expect(h.sensors).toEqual([]);
    expect(h.aligns).toEqual([]);
    expect(h.status).toBe("connected");
    expect(logs.join("\n")).not.toContain(String(LATITUDE));
  });

  it("starts a new connection with no subscription", async () => {
    const h = await paired();
    h.subscribeSensors(["location"]);
    phone.send(reading);
    await settle();
    expect(h.sensors).toHaveLength(1);
    await h.disconnect();
    expect(h.sensors).toHaveLength(1);
    await h.connect();
    await h.waitForIdle();
    phone.send(reading);
    await settle();
    expect(h.sensors).toEqual([]);
    expect(phone.of("sensors.sub")).toHaveLength(1);
  });

  it("is only for a phone link", async () => {
    const pc = await new FakePc().start();
    try {
      const h = headset();
      expect(() => h.subscribeSensors(["battery"])).toThrow("no link to a phone");
      await h.pairWithUri(pc.uri());
      await h.waitForIdle();
      expect(() => h.subscribeSensors(["battery"])).toThrow("no link to a phone");
      pc.send(reading);
      await pc.push();
      expect(h.sensors).toEqual([]);
      expect(h.status).toBe("connected");
    } finally {
      await pc.stop();
    }
  });
});
