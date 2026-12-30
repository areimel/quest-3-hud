import { createServer } from "node:http";
import { request as httpRequest } from "node:http";
import type { AddressInfo } from "node:net";
import { deriveDescriberKey } from "@quest3hud/schema/link/crypto";
import { formatCode } from "@quest3hud/schema/link/pairUri";
import { afterEach, describe, expect, it } from "vitest";
import { isAllowedHostHeader, isAllowedRemote } from "../../src/link/http.ts";
import { localAddresses } from "../../src/link/addresses.ts";
import type { Interfaces } from "../../src/link/addresses.ts";
import { hello, HS, linkFixtures, shake, until } from "./fixtures.ts";

const fixtures = linkFixtures();
afterEach(() => fixtures.cleanUp());

async function paired() {
  const running = await fixtures.start();
  const offer = await running.server.control.startPairing();
  const client = fixtures.client(running.server.port());
  const result = await shake(client, { mode: "pair-qr", uri: offer.uri });
  expect(result.reply.type).toBe("welcome");
  return { ...running, offer, client, deviceSecret: result.deviceSecret! };
}

describe("link server", () => {
  it("pairs by QR code, hands messages on in order and disposes on close", async () => {
    const { server, store, sessions, logs, offer, client, deviceSecret } = await paired();
    expect(offer.code).toMatch(/^[0-9A-Z]{4}-[0-9A-Z]{4}$/);
    expect((await store.devices.get())?.name).toBe("Quest 3");
    expect(Buffer.from((await store.devices.revealDeviceSecret(HS))!)).toEqual(deviceSecret);
    expect(await server.control.pairingStatus()).toMatchObject({
      offer: "used",
      headset: { deviceId: HS },
    });

    client.send({ type: "ping", sentMs: 1 });
    client.send({ type: "from.the.future" });
    client.send({ type: "ping", sentMs: 2 });
    client.send({ type: "sync.done", count: 0 });
    const calls = sessions[0]!.calls;
    await until(() => calls.length === 4);
    expect(calls).toEqual(["start", "ping 1", "ping 2", "sync.done"]);
    expect((await server.control.status()).connected).toBe(true);

    client.socket.close(1000);
    await until(() => calls.includes("dispose"));
    expect((await server.control.status()).connected).toBe(false);

    const all = logs.join("\n");
    for (const secret of [
      offer.code,
      offer.code.replace("-", ""),
      offer.uri,
      deriveDescriberKey(deviceSecret),
      deviceSecret.toString("hex"),
      deviceSecret.toString("base64url"),
    ]) {
      expect(all).not.toContain(secret);
    }
  });

  it("pairs by typed code and resumes, the newer link replacing the older", async () => {
    const { server, sessions } = await fixtures.start();
    const offer = await server.control.startPairing();
    const first = fixtures.client(server.port());
    const { reply, deviceSecret } = await shake(first, {
      mode: "pair-code",
      code: formatCode(offer.code.replace("-", "")).toLowerCase(),
    });
    expect(reply).toMatchObject({ type: "welcome", addresses: ["127.0.0.1"], port: server.port() });

    const second = fixtures.client(server.port());
    const resumed = await shake(second, { mode: "resume", deviceSecret: deviceSecret! });
    expect(resumed.reply.type).toBe("welcome");
    expect(await first.closed).toBe(4409);
    await until(() => sessions.length === 2);
    expect(sessions[0]!.calls).toEqual(["start", "dispose"]);
    expect(sessions[1]!.calls).toEqual(["start"]);
  });

  it("keeps what the last link reported until the next one has synced", async () => {
    const { server, sessions, client, deviceSecret } = await paired();
    const rejected = [{ id: "timer" as const, code: "invalid", message: "bad" }];
    sessions[0]!.deps.onStatus({ phase: "live", lastSyncMs: 5, rejected });
    client.socket.close(1000);
    const again = fixtures.client(server.port());
    await shake(again, { mode: "resume", deviceSecret });
    await until(() => sessions.length === 2);
    sessions[1]!.deps.onStatus({ phase: "syncing", lastSyncMs: null, rejected: [] });
    expect(await server.control.status()).toMatchObject({ lastSyncMs: 5, rejected });
    sessions[1]!.deps.onStatus({ phase: "live", lastSyncMs: 9, rejected: [] });
    expect(await server.control.status()).toMatchObject({ lastSyncMs: 9, rejected: [] });
  });

  it("forgets the headset: unpair, 4410, no record, and resume is then unknown", async () => {
    const { server, store, client, deviceSecret } = await paired();
    const seen: boolean[] = [];
    server.onStatus((status) => seen.push(status.connected));
    await server.control.forget();
    expect(await client.next()).toEqual({ type: "unpair" });
    expect(await client.closed).toBe(4410);
    expect(await store.devices.get()).toBeNull();
    const again = fixtures.client(server.port());
    const { reply } = await shake(again, { mode: "resume", deviceSecret });
    expect(reply).toMatchObject({ type: "error", code: "unknown-device" });
    expect(await again.closed).toBe(4401);
    await until(() => seen.at(-1) === false);
  });

  it("unpairs the old headset when another one pairs", async () => {
    const { server, store, client } = await paired();
    const offer = await server.control.startPairing();
    const other = "hs_00000000000000bb";
    const next = fixtures.client(server.port());
    const { reply } = await shake(next, { mode: "pair-qr", uri: offer.uri }, other);
    expect(reply.type).toBe("welcome");
    expect(await client.next()).toEqual({ type: "unpair" });
    expect(await client.closed).toBe(4410);
    expect((await store.devices.get())?.deviceId).toBe(other);
  });

  it("removes the record when the session hears unpair", async () => {
    const { store, sessions } = await paired();
    await sessions[0]!.deps.onUnpair();
    sessions[0]!.deps.close(4410, "unpaired");
    expect(await store.devices.get()).toBeNull();
  });

  it("answers errors with their close codes", async () => {
    const { server, client, sessions } = await paired();
    client.send("{");
    expect(await client.next()).toMatchObject({ type: "error", code: "bad-message" });
    expect(await client.closed).toBe(4400);
    await until(() => sessions[0]!.calls.includes("dispose"));

    const stranger = fixtures.client(server.port());
    await stranger.opened;
    stranger.send({ ...hello("pair-qr", Buffer.alloc(32)), deviceName: "x".repeat(5000) });
    expect(await stranger.next()).toMatchObject({ type: "error", code: "too-large" });
    expect(await stranger.closed).toBe(4413);

    const closed = fixtures.client(server.port());
    const { reply } = await shake(closed, { mode: "pair-code", code: "00000000" });
    expect(reply).toMatchObject({ code: "pairing-closed" });
  });

  it("answers a wrong code after a pause", async () => {
    const { server } = await fixtures.start();
    const offer = await server.control.startPairing();
    const code = offer.code.startsWith("0") ? "11111111" : "00000000";
    const started = Date.now();
    const { reply } = await shake(fixtures.client(server.port()), { mode: "pair-code", code });
    expect(reply).toMatchObject({ code: "bad-proof", attemptsLeft: 2 });
    expect(Date.now() - started).toBeGreaterThanOrEqual(950);
  });

  it("allows eight unauthenticated connections", async () => {
    const { server } = await fixtures.start();
    const waiting = Array.from({ length: 8 }, () => fixtures.client(server.port()));
    await Promise.all(waiting.map((client) => client.opened));
    await expect(fixtures.client(server.port()).opened).rejects.toThrow("503");
    waiting[0]!.socket.close();
    await waiting[0]!.closed;
    await new Promise((resolve) => setTimeout(resolve, 50));
    await fixtures.client(server.port()).opened;
  });

  it("refuses web pages, names as hosts, unknown routes and wrong methods", async () => {
    const { server, base } = await fixtures.start();
    await expect(
      fixtures.client(server.port(), { origin: "http://example.com" }).opened,
    ).rejects.toThrow("403");
    const status = (path: string, method: string, headers: Record<string, string> = {}) =>
      new Promise<number>((resolve, reject) => {
        const req = httpRequest(base + path, { method, headers }, (response) => {
          response.resume();
          resolve(response.statusCode ?? 0);
        });
        req.on("error", reject).end();
      });
    expect(await status("/v1/models", "GET", { origin: "null" })).toBe(403);
    expect(await status("/v1/models", "GET", { host: "rebound.example:47800" })).toBe(403);
    expect(await status("/nothing", "GET")).toBe(404);
    expect(await status("/v1/models", "POST")).toBe(405);
    expect(await status("/link", "GET")).toBe(426);
  });

  it("reports a taken port instead of throwing, and moves when told to", async () => {
    const other = createServer();
    await new Promise<void>((resolve) => other.listen(0, "127.0.0.1", resolve));
    const taken = (other.address() as AddressInfo).port;
    try {
      const { server, store } = await fixtures.start({}, taken);
      const status = await server.control.status();
      expect(status).toMatchObject({ port: taken, connected: false });
      expect(status.problem).toContain("in use");
      await expect(server.control.startPairing()).rejects.toMatchObject({ code: "unavailable" });

      const free = createServer();
      await new Promise<void>((resolve) => free.listen(0, "127.0.0.1", resolve));
      const port = (free.address() as AddressInfo).port;
      await new Promise((resolve) => free.close(resolve));
      await server.control.setPort(port);
      expect(await server.control.status()).toMatchObject({ port });
      expect((await server.control.status()).problem).toBeUndefined();
      expect(await store.settings.get("linkPort")).toBe(port);
      await server.start();
      expect(server.port()).toBe(port);
    } finally {
      other.close();
    }
  });

  it("uses the PC name setting in the QR code", async () => {
    const { server, store } = await fixtures.start();
    expect((await server.control.startPairing()).uri).toContain("&n=Workshop%20PC&");
    await store.settings.set("pcName", "Bench");
    expect((await server.control.startPairing()).uri).toContain("&n=Bench&");
  });
});

describe("who may connect", () => {
  it("accepts local addresses only", () => {
    for (const ok of ["127.0.0.1", "192.168.1.4", "::ffff:10.0.0.2", "::1", "fe80::1%eth0"]) {
      expect(isAllowedRemote(ok)).toBe(true);
    }
    for (const no of ["8.8.8.8", "::ffff:1.2.3.4", "2001:db8::1", undefined]) {
      expect(isAllowedRemote(no)).toBe(false);
    }
  });

  it("wants an IP literal or localhost as Host", () => {
    for (const ok of ["192.168.1.2:47800", "localhost", "[::1]:80", "127.0.0.1"]) {
      expect(isAllowedHostHeader(ok)).toBe(true);
    }
    for (const no of ["pc.local", "evil.example:47800", "", undefined]) {
      expect(isAllowedHostHeader(no)).toBe(false);
    }
  });

  it("orders this computer's addresses and leaves bridges out", () => {
    const at = (address: string, internal = false) =>
      [{ address, internal, family: "IPv4" }] as unknown as Interfaces[string];
    const interfaces: Interfaces = {
      lo: at("127.0.0.1", true),
      docker0: at("172.17.0.1"),
      tun0: at("10.8.0.2"),
      eth0: at("192.168.1.9"),
      wlan0: at("192.168.1.20"),
      wan: at("203.0.113.5"),
      usb0: at("169.254.3.3"),
    };
    expect(localAddresses(interfaces, "wlan0")).toEqual(["192.168.1.20", "192.168.1.9", "10.8.0.2"]);
    expect(localAddresses({ lo: interfaces["lo"], usb0: interfaces["usb0"] }, undefined)).toEqual([
      "169.254.3.3",
    ]);
    // Loopback is not an address a headset can reach: offline means none, unless asked for.
    expect(localAddresses({ lo: interfaces["lo"] }, undefined)).toEqual([]);
    expect(localAddresses({ lo: interfaces["lo"] }, undefined, { includeInternal: true })).toEqual([
      "127.0.0.1",
    ]);
  });
});
