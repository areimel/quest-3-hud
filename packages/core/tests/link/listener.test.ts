// The listener's life: changing the port, retrying a taken one, closing, the frame limit before
// authentication, and stopping a listener that only pairing needed.
import { createServer } from "node:net";
import type { AddressInfo, Server } from "node:net";
import { afterEach, describe, expect, it } from "vitest";
import { linkFixtures, shake, until } from "./fixtures.ts";

const fixtures = linkFixtures();
const blockers: Server[] = [];
afterEach(async () => {
  await fixtures.cleanUp();
  for (const blocker of blockers.splice(0)) blocker.close();
});

/** Another program holding a port on 127.0.0.1. */
async function occupy(port = 0): Promise<{ blocker: Server; port: number }> {
  const blocker = createServer();
  await new Promise<void>((resolve) => blocker.listen(port, "127.0.0.1", resolve));
  blockers.push(blocker);
  return { blocker, port: (blocker.address() as AddressInfo).port };
}

const release = (blocker: Server) => new Promise((resolve) => blocker.close(resolve));

async function freePort(): Promise<number> {
  const { blocker, port } = await occupy();
  await release(blocker);
  return port;
}

async function paired() {
  const running = await fixtures.start();
  const offer = await running.server.control.startPairing();
  const client = fixtures.client(running.server.port());
  const { reply } = await shake(client, { mode: "pair-qr", uri: offer.uri });
  expect(reply.type).toBe("welcome");
  return { ...running, client };
}

/** A connection that is refused or accepted, without a handshake. */
const reachable = (port: number) =>
  fixtures.client(port).opened.then(
    () => true,
    () => false,
  );

describe("changing the port", () => {
  it("keeps the old listener, the link and the setting when the new port is taken", async () => {
    const { server, store, client, sessions } = await paired();
    const old = server.port();
    const { port: taken } = await occupy();
    await expect(server.control.setPort(taken)).rejects.toMatchObject({
      code: "unavailable",
      message: expect.stringContaining("in use"),
    });
    expect(server.port()).toBe(old);
    expect(await store.settings.get("linkPort")).toBeUndefined();
    const status = await server.control.status();
    expect(status).toMatchObject({ port: old, connected: true });
    expect(status.problem).toBeUndefined();
    client.send({ type: "ping", sentMs: 1 });
    await until(() => sessions[0]!.calls.includes("ping 1"));
  });

  it("keeps the link when the port does not change", async () => {
    const { server, store, client, sessions } = await paired();
    await server.control.setPort(server.port());
    expect(await store.settings.get("linkPort")).toBe(server.port());
    expect(sessions[0]!.calls).not.toContain("dispose");
    expect(client.socket.readyState).toBe(client.socket.OPEN);
  });

  it("moves to a free port, closing the old listener", async () => {
    const { server, store, client } = await paired();
    const old = server.port();
    const next = await freePort();
    await server.control.setPort(next);
    expect(await client.closed).toBe(1000);
    expect(server.port()).toBe(next);
    expect(await store.settings.get("linkPort")).toBe(next);
    expect(await reachable(next)).toBe(true);
    expect(await reachable(old)).toBe(false);
  });
});

describe("a port taken at launch", () => {
  const fast = { retryDelayMs: { first: 10, max: 40 } };

  it("is retried until it is free", async () => {
    const { blocker, port } = await occupy();
    const { server } = await fixtures.start(fast, port);
    await new Promise((resolve) => setTimeout(resolve, 60));
    expect((await server.control.status()).problem).toContain("in use");
    await release(blocker);
    await until(async () => !(await server.control.status()).problem);
    expect(server.port()).toBe(port);
    expect(await reachable(port)).toBe(true);
  });

  it("is not retried after stop", async () => {
    const { blocker, port } = await occupy();
    const { server } = await fixtures.start(fast, port);
    await server.stop();
    await release(blocker);
    await new Promise((resolve) => setTimeout(resolve, 100));
    expect(await reachable(port)).toBe(false);
  });
});

describe("while closing", () => {
  it("can still be asked for its port and status", async () => {
    const { server } = await paired();
    const port = server.port();
    let done = false;
    const stopped = server.stop().then(() => void (done = true));
    while (!done) {
      expect(server.port()).toBe(port);
      expect((await server.control.status()).port).toBe(port);
      await new Promise((resolve) => setImmediate(resolve));
    }
    await stopped;
  });
});

describe("the size of a message", () => {
  it("is cut off at the socket before authentication", async () => {
    const { server } = await fixtures.start();
    const stranger = fixtures.client(server.port());
    await stranger.opened;
    stranger.send("x".repeat(100_000));
    expect(await stranger.closed).toBe(1009);
  });

  it("is the full one after authentication", async () => {
    const { client, sessions } = await paired();
    client.send({ type: "from.the.future", padding: "x".repeat(100_000) });
    client.send({ type: "ping", sentMs: 1 });
    await until(() => sessions[0]!.calls.includes("ping 1"));
  });
});

describe("a listener started for pairing", () => {
  /** A server that is off, as with `startLinkAtLaunch` off and no headset. */
  async function off(startLinkAtLaunch = false) {
    const running = await fixtures.start();
    await running.server.stop();
    await running.store.settings.set("startLinkAtLaunch", startLinkAtLaunch);
    // Never the default port, which a running app may hold.
    await running.store.settings.set("linkPort", await freePort());
    const offer = await running.server.control.startPairing();
    return { ...running, offer, port: running.server.port() };
  }

  it("stops when the offer is cancelled unused", async () => {
    const { server, port } = await off();
    await server.control.cancelPairing();
    expect(await reachable(port)).toBe(false);
  });

  it("stays when the app starts the link at launch", async () => {
    const { server, port } = await off(true);
    await server.control.cancelPairing();
    expect(await reachable(port)).toBe(true);
  });

  it("stays once a headset has paired", async () => {
    const { server, port, offer } = await off();
    const { reply } = await shake(fixtures.client(port), { mode: "pair-qr", uri: offer.uri });
    expect(reply.type).toBe("welcome");
    await server.control.cancelPairing();
    expect(await reachable(port)).toBe(true);
  });

  it("is left alone when something else started it", async () => {
    const { server, store } = await fixtures.start();
    await store.settings.set("startLinkAtLaunch", false);
    await server.control.startPairing();
    await server.control.cancelPairing();
    expect(await reachable(server.port())).toBe(true);
  });

  it("does not keep retrying after pairing could not start", async () => {
    const { blocker, port } = await occupy();
    const { server, store } = await fixtures.start({ retryDelayMs: { first: 10, max: 40 } });
    await server.stop();
    await store.settings.set("startLinkAtLaunch", false);
    await store.settings.set("linkPort", port);
    await expect(server.control.startPairing()).rejects.toMatchObject({ code: "unavailable" });
    await release(blocker);
    await new Promise((resolve) => setTimeout(resolve, 100));
    expect(await reachable(port)).toBe(false);
  });
});
