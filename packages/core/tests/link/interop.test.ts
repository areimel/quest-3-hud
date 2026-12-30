// The server with the real sync session and describer route against the simulated headset.
import { afterEach, describe, expect, it } from "vitest";
import { createDescriberRoute } from "../../src/ai/describerRoute.ts";
import { SimulatedHeadset } from "../../src/sim/headset.ts";
import { createSyncSession } from "../../src/sync/session.ts";
import { linkFixtures, until } from "./fixtures.ts";

const fixtures = linkFixtures();
const headsets: SimulatedHeadset[] = [];
afterEach(async () => {
  for (const headset of headsets.splice(0)) await headset.disconnect();
  await fixtures.cleanUp();
});

describe("with the sync engine and the simulated headset", () => {
  it("pairs, syncs, reconnects and unpairs", async () => {
    const { server, store } = await fixtures.start({
      createSession: createSyncSession,
      describer: createDescriberRoute({} as never),
    });
    const headset = new SimulatedHeadset();
    headsets.push(headset);
    await headset.pairWithUri((await server.control.startPairing()).uri);
    await headset.waitForIdle();
    await until(async () => (await server.control.status()).lastSyncMs !== null);
    expect(await server.control.status()).toMatchObject({ connected: true, rejected: [] });

    await headset.disconnect();
    await headset.connect();
    await headset.waitForIdle();
    expect(headset.status).toBe("connected");

    await headset.forget();
    await until(async () => (await store.devices.get()) === null);
  });
});
