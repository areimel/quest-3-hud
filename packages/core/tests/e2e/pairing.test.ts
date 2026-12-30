// Pairing, forgetting and restarting, through the service and the simulated headset.
import { protocol } from "@quest3hud/schema/contract";
import { deriveDescriberKey } from "@quest3hud/schema/link/crypto";
import { afterEach, beforeEach, describe, expect, it } from "vitest";

import { addSampleContent } from "../../src/sim/fixtures.ts";
import { createRig, pair, waitFor } from "./fixtures.ts";
import type { Rig } from "./fixtures.ts";

let rig: Rig;
beforeEach(() => {
  rig = createRig();
});
afterEach(() => rig.cleanUp());

const models = (port: number, key: string) =>
  fetch(`http://127.0.0.1:${port}/v1/models`, { headers: { authorization: `Bearer ${key}` } });

describe("pairing", () => {
  it("pairs with the QR link and reports the headset", async () => {
    const pc = await rig.pc();
    const headset = rig.headset();
    await pair(pc, headset);
    const name = "Simulated headset";
    const paired = { deviceId: headset.deviceId, name };
    expect((await pc.client.invoke("pair.status")).output).toMatchObject({
      offer: "used",
      headset: paired,
    });
    await waitFor(async () => (await pc.client.invoke("link.status")).output.lastSyncMs);
    expect((await pc.client.invoke("link.status")).output).toMatchObject({
      connected: true,
      headset: paired,
      rejected: [],
    });
  });

  it("pairs with the typed code", async () => {
    const pc = await rig.pc();
    const headset = rig.headset();
    const offer = await pc.offer();
    await headset.pairWithCode("127.0.0.1", offer.port, offer.code);
    await waitFor(async () => (await pc.client.invoke("link.status")).output.connected);
  });

  it("locks the typed code after three wrong tries", { timeout: 20_000 }, async () => {
    const pc = await rig.pc();
    const headset = rig.headset();
    const offer = await pc.offer();
    const wrong = offer.code === "0000-0000" ? "1111-1111" : "0000-0000";
    expect(protocol.codeMaxAttempts).toBe(3);
    for (let n = 0; n < 3; n++) {
      await expect(headset.pairWithCode("127.0.0.1", offer.port, wrong)).rejects.toThrow();
    }
    expect((await pc.client.invoke("pair.status")).output.offer).toBe("locked");
    await expect(headset.pairWithCode("127.0.0.1", offer.port, offer.code)).rejects.toThrow();
    expect((await pc.client.invoke("pair.status")).output.headset).toBeNull();
    // The QR link still works.
    await headset.pairWithUri(offer.uri);
    expect(headset.status).toBe("connected");
  });
});

describe("forgetting", () => {
  it("tells a connected headset and stops its keys", async () => {
    const pc = await rig.pc();
    const headset = rig.headset();
    await pair(pc, headset);
    const key = deriveDescriberKey(headset.pairing()!.deviceSecret);
    expect((await models(pc.port, key)).status).toBe(200);

    const { output } = await pc.client.invoke("pair.forget");
    expect(output.headset).toBeNull();
    await waitFor(() => headset.status === "stopped" && headset.pairing() === undefined);
    expect((await models(pc.port, key)).status).toBe(401);
    await expect(headset.connect()).rejects.toThrow();
  });

  it("refuses a headset that was away when forgotten", async () => {
    const pc = await rig.pc();
    const headset = rig.headset();
    await pair(pc, headset);
    await headset.disconnect();
    await pc.client.invoke("pair.forget");
    expect(headset.pairing()).toBeDefined();
    await expect(headset.connect()).rejects.toThrow();
    expect(headset.status).toBe("stopped");
    expect((await pc.client.invoke("link.status")).output.connected).toBe(false);
  });
});

describe("a restarted PC", () => {
  it("keeps the pairing and the documents", async () => {
    const first = await rig.pc();
    const headset = rig.headset();
    addSampleContent(headset);
    await pair(first, headset);
    await waitFor(async () => (await first.client.invoke("catalog.list")).output.total === 2);
    await headset.disconnect();
    const { lastSyncMs } = (await first.client.invoke("link.status")).output;
    expect(lastSyncMs).not.toBeNull();
    await first.host.close();

    // Nothing asks for the link: a paired headset is enough to start it.
    const second = await rig.pc();
    expect(second.port).toBe(first.port);
    expect((await second.client.invoke("link.status")).output).toMatchObject({ connected: false, lastSyncMs });
    await headset.connect();
    await headset.waitForIdle();
    expect((await second.client.invoke("catalog.list")).output.total).toBe(2);
    expect((await second.client.invoke("pair.status")).output).toMatchObject({
      offer: "none",
      headset: { deviceId: headset.deviceId },
    });
  });
});
