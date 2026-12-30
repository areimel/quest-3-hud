// What an `unpair` from the headset does to the stored pairing and the reported status.
import type { LinkStatus } from "../../src/ops/context.ts";
import { afterEach, describe, expect, it } from "vitest";
import type { LinkSessionDeps } from "../../src/link/seams.ts";
import type { SqliteDocumentStore } from "../../src/store/documents.ts";
import type { FilePictureStore } from "../../src/store/pictures.ts";
import { HS, linkFixtures, shake, until } from "./fixtures.ts";

const fixtures = linkFixtures();
afterEach(() => fixtures.cleanUp());

type Deps = LinkSessionDeps<SqliteDocumentStore, FilePictureStore>;

/** A server whose sessions take as long over a ping as the test wants, and hear `unpair`. */
async function paired() {
  const sessions: Deps[] = [];
  let release = () => {};
  const gate = new Promise<void>((resolve) => (release = resolve));
  const calls: string[] = [];
  const running = await fixtures.start({
    createSession: (deps) => {
      sessions.push(deps);
      return {
        start: () => {},
        receive: async (message) => {
          calls.push(message.type);
          if (message.type === "ping") await gate;
          if (message.type === "unpair") await deps.onUnpair?.();
        },
        dispose: () => void calls.push("dispose"),
      };
    },
  });
  const offer = await running.server.control.startPairing();
  const client = fixtures.client(running.server.port());
  const result = await shake(client, { mode: "pair-qr", uri: offer.uri });
  expect(result.reply.type).toBe("welcome");
  return { ...running, client, sessions, calls, release: () => release() };
}

const rejected = [{ id: "timer" as const, code: "invalid", message: "bad" }];

describe("link hub and unpair", () => {
  it("unpairs although the headset closed while earlier work was running", async () => {
    const { server, store, client, calls, release } = await paired();
    client.send({ type: "ping", sentMs: 1 });
    client.send({ type: "unpair" });
    client.socket.close(1000);
    await client.closed;
    // Long enough for the PC to see the close too.
    await new Promise((resolve) => setTimeout(resolve, 50));
    release();
    await until(async () => (await store.devices.get()) === null);
    await until(() => calls.includes("dispose"));
    expect((await server.control.status()).connected).toBe(false);
  });

  it("clears the rejected list and says so", async () => {
    const { server, store, sessions } = await paired();
    sessions[0]!.onStatus({ phase: "live", lastSyncMs: 5, rejected });
    const seen: LinkStatus[] = [];
    server.onStatus((status) => seen.push(status));
    await sessions[0]!.onUnpair?.();
    expect(await store.devices.get()).toBeNull();
    await until(() => seen.at(-1)?.headset === null && seen.at(-1)?.rejected.length === 0);
    expect((await server.control.status()).rejected).toEqual([]);
  });

  it("unpairs from a link that is no longer the live one, if the pairing is the same", async () => {
    const { server, store, client, sessions } = await paired();
    client.socket.close(1000);
    await until(async () => !(await server.control.status()).connected);
    await sessions[0]!.onUnpair?.();
    expect(await store.devices.get()).toBeNull();
  });

  it("leaves a newer pairing alone when a link of an earlier one says unpair", async () => {
    const { server, store, sessions } = await paired();
    const offer = await server.control.startPairing();
    const next = fixtures.client(server.port());
    expect((await shake(next, { mode: "pair-qr", uri: offer.uri })).reply.type).toBe("welcome");
    await until(() => sessions.length === 2);
    sessions[1]!.onStatus({ phase: "live", lastSyncMs: 5, rejected });
    await sessions[0]!.onUnpair?.();
    expect((await store.devices.get())?.deviceId).toBe(HS);
    expect((await server.control.status()).rejected).toEqual(rejected);
  });
});
