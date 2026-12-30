// Pairing, the handshake, resume, the describer requests, pictures and what the log may hold.
import { afterEach, beforeEach, describe, expect, it } from "vitest";

import { deriveDescriberKey, toBase64url } from "@quest3hud/schema/link/crypto";
import { formatCode } from "@quest3hud/schema/link/pairUri";

import { runFakeHeadset } from "../../src/sim/demo.ts";
import { BLUE_JPEG, RED_JPEG, addSampleContent } from "../../src/sim/fixtures.ts";
import { SimulatedHeadset } from "../../src/sim/headset.ts";
import type { HeadsetOptions } from "../../src/sim/headset.ts";
import { FakePc, pictureInfo } from "./fake-pc.ts";

let pc: FakePc;
let headsets: SimulatedHeadset[] = [];
let logs: string[] = [];

function headset(options: HeadsetOptions = {}): SimulatedHeadset {
  const made = new SimulatedHeadset(options);
  made.onLog((line) => logs.push(line));
  headsets.push(made);
  return made;
}

beforeEach(async () => {
  pc = await new FakePc().start();
  headsets = [];
  logs = [];
});

afterEach(async () => {
  for (const each of headsets) await each.disconnect();
  await pc.stop();
});

describe("pairing", () => {
  it.each([
    ["the QR link", (h: SimulatedHeadset) => h.pairWithUri(pc.uri())],
    ["a typed code", (h: SimulatedHeadset) => h.pairWithCode("127.0.0.1", pc.port, formatCode(pc.code).toLowerCase())],
  ])("by %s gives both sides the same keys", async (_, pair) => {
    const h = headset();
    await pair(h);
    await h.waitForIdle();
    expect(h.status).toBe("connected");
    expect(h.pairing()!.deviceSecret).toEqual(pc.deviceSecret);
    expect(h.describerSettings()).toEqual({
      serverUrl: `http://127.0.0.1:${pc.port}`,
      model: "default",
      apiKey: deriveDescriberKey(pc.deviceSecret!),
      enabled: true,
    });
    expect(await h.testServer()).toEqual({ ok: true, status: 200, message: "Connected." });
  });

  it("is refused with a wrong secret and saves nothing", async () => {
    const h = headset({ autoReconnect: true, reconnectDelaysMs: [5] });
    await expect(h.pairWithUri(pc.uri(new Uint8Array(16)))).rejects.toThrow("That code did not work.");
    expect(h.status).toBe("stopped");
    expect(h.pairing()).toBeUndefined();
    expect(h.describerSettings().enabled).toBe(false);
  });

  it("does not connect for an unusable code or address", async () => {
    const h = headset();
    await expect(h.pairWithCode("127.0.0.1", pc.port, "123")).rejects.toThrow("cannot be used");
    await expect(h.pairWithCode("8.8.8.8", pc.port, pc.code)).rejects.toThrow("cannot be used");
    expect(pc.connections).toBe(0);
  });
});

describe("resume", () => {
  it("reconnects with the device secret, also by itself", async () => {
    const h = headset({ autoReconnect: true, reconnectDelaysMs: [5] });
    await h.pairWithUri(pc.uri());
    await h.disconnect();
    await h.connect();
    expect(logs).toContain("link: connected (resume)");
    pc.drop();
    await pc.until(() => pc.connections === 3 && h.status === "connected");
    await h.waitForIdle();
  });

  it("says to pair again after a rejected proof, and does not retry", async () => {
    const h = headset({ autoReconnect: true, reconnectDelaysMs: [5] });
    await h.pairWithUri(pc.uri());
    pc.deviceSecret = Buffer.alloc(32, 7);
    pc.drop();
    await pc.until(() => h.status === "stopped");
    await new Promise((resolve) => setTimeout(resolve, 60));
    expect(h.problem).toBe("Pair again.");
    expect(pc.connections).toBe(2);
    expect(h.pairing()).toBeDefined();
  });

  it("keeps the pairing when the PC no longer knows it", async () => {
    const h = headset();
    await h.pairWithUri(pc.uri());
    await h.disconnect();
    pc.deviceSecret = undefined;
    await expect(h.connect()).rejects.toThrow("The PC no longer knows this headset. Pair again.");
    expect(h.pairing()).toBeDefined();
  });

  it("removes the pairing on unpair from either side", async () => {
    const h = headset();
    await h.pairWithUri(pc.uri());
    await h.waitForIdle();
    pc.send({ type: "unpair" });
    await pc.until(() => h.status === "stopped");
    expect(h.pairing()).toBeUndefined();
    expect(h.describerSettings()).toMatchObject({ apiKey: "", enabled: false });

    await h.pairWithUri(pc.uri());
    await h.forget();
    await pc.until(() => pc.of("unpair").length === 1);
    expect(h.pairing()).toBeUndefined();
  });
});

describe("the Scan server", () => {
  it("sends the headset's request byte for byte and reads the reply", async () => {
    const h = headset();
    await h.pairWithUri(pc.uri());
    const reply = await h.describe(RED_JPEG, "scissors");
    expect(reply).toMatchObject({ ok: true, description: { name: "Scissors", details: ["Steel"] } });
    const sent = pc.describeRequests[0]!;
    expect(sent.startsWith('{"model":"default","messages":[{"role":"system","content":"You identify ')).toBe(true);
    expect(sent).toContain(
      `{"type":"image_url","image_url":{"url":"data:image/jpeg;base64,${RED_JPEG.toString("base64")}"}},` +
        '{"type":"text","text":"Identify the main object in this photo. The on-device detector guessed ' +
        '\\"scissors\\". Treat that as a hint which may be wrong."}',
    );
    expect(sent.endsWith('"additionalProperties":false}}},"max_tokens":400,"temperature":0.2,"stream":false}')).toBe(true);
  });
});

describe("pictures", () => {
  it("uploads what the PC wants and downloads what the headset lacks", async () => {
    const h = headset({ clockSkewMs: 5 * 60_000 });
    const own = h.addScan({ label: "cup", jpeg: RED_JPEG });
    await h.pairWithUri(pc.uri());
    await h.waitForIdle();
    pc.send({ type: "pictures.want", ids: [own, "gone"] });
    await pc.until(() => pc.pictures.has(own));
    expect(pc.pictures.get(own)).toEqual(RED_JPEG);

    pc.pictures.set("restored", BLUE_JPEG);
    const description = { name: "Cup", category: "", summary: "", details: [] };
    const scan = { id: "restored", savedUtcMs: 1, label: "cup", confidence: 1, distanceMetres: 0, description,
      notes: "", tags: [], picture: pictureInfo(BLUE_JPEG) };
    await pc.push({ id: "scan/restored", rev: { t: Date.now(), d: "pc_ffeeddccbbaa9988" }, body: scan });
    await h.waitForIdle();
    expect(h.picture("restored")).toEqual(BLUE_JPEG);
  });
});

describe("the log", () => {
  it("holds no secret, code, key, proof or nonce", async () => {
    const h = headset();
    addSampleContent(h);
    await h.pairWithCode("127.0.0.1", pc.port, pc.code);
    await h.describe(RED_JPEG);
    await h.disconnect();
    await h.connect();
    await h.waitForIdle();
    const all = logs.join("\n");
    const hidden = [
      ...pc.secrets, pc.code, formatCode(pc.code), toBase64url(pc.secret), toBase64url(pc.deviceSecret!),
      pc.deviceSecret!.toString("hex"), deriveDescriberKey(pc.deviceSecret!), RED_JPEG.toString("base64"),
    ];
    expect(logs.length).toBeGreaterThan(3);
    for (const secret of hidden) expect(all.includes(secret)).toBe(false);
  });
});

describe("the demo", () => {
  it("pairs, edits now and then and stops on abort", async () => {
    const stop = new AbortController();
    const lines: string[] = [];
    const run = runFakeHeadset({ uri: pc.uri(), log: (l) => lines.push(l), signal: stop.signal, editIntervalMs: 20 });
    await pc.until(() => lines.filter((l) => l.startsWith("edit:")).length >= 3);
    stop.abort();
    await run;
    expect(lines.at(-1)).toBe("stopped");
    expect(pc.sentDocs().some((d) => d.id.startsWith("scan/"))).toBe(true);
  });
});
