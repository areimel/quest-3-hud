// The receive backlog, the outbound buffer and what a peer's close leaves behind, over a socket
// stand-in so that the order of events is exact.
import { EventEmitter } from "node:events";
import { CLOSE_CODES, protocol } from "@quest3hud/schema/contract";
import type { LinkMessage } from "@quest3hud/schema/link/messages";
import type { WebSocket } from "ws";
import { describe, expect, it } from "vitest";
import { serveLink } from "../../src/link/connection.ts";
import type { LinkConnection } from "../../src/link/connection.ts";
import { createOfferBook } from "../../src/link/offers.ts";
import { BACKLOG_LIMITS } from "../../src/link/queue.ts";
import type { BacklogLimits } from "../../src/link/queue.ts";
import { HS, shake, until } from "./fixtures.ts";
import type { Client } from "./fixtures.ts";

class FakeSocket extends EventEmitter {
  readonly OPEN = 1;
  readonly CLOSED = 3;
  readyState = 1;
  bufferedAmount = 0;
  paused = false;
  closeCode: number | null = null;
  sent: LinkMessage[] = [];
  send(text: string) {
    this.sent.push(JSON.parse(text) as LinkMessage);
  }
  pause() {
    this.paused = true;
  }
  resume() {
    this.paused = false;
  }
  close(code: number) {
    this.closeCode ??= code;
  }
  terminate() {}
  deliver(message: unknown) {
    this.emit("message", Buffer.from(JSON.stringify(message)), false);
  }
  peerCloses() {
    this.readyState = this.CLOSED;
    this.emit("close");
  }
}

const ping = (sentMs: number) => ({ type: "ping", sentMs });

/** An authenticated connection whose handler holds every message until `release`. */
async function authenticated(limits?: BacklogLimits) {
  const socket = new FakeSocket();
  const secret = new Uint8Array(32).fill(7);
  const events: string[] = [];
  let release = () => {};
  const gate = new Promise<void>((resolve) => (release = resolve));
  let connection!: LinkConnection;
  connection = serveLink(socket as unknown as WebSocket, {
    pcId: "pc_00000000000000aa",
    pcName: async () => "PC",
    appVersion: "0.1.0",
    offers: createOfferBook(() => Date.now()),
    deviceSecret: async () => secret,
    welcomeAddress: () => ({ addresses: ["127.0.0.1"], port: 1 }),
    log: { info: () => {}, warn: () => {}, error: () => {} },
    limits,
    settled: () => {},
    authenticated: async (_peer, _connection, sendWelcome) => {
      sendWelcome();
      return {
        async receive(message) {
          await gate;
          events.push(message.type === "ping" ? `ping ${message.sentMs}` : message.type);
        },
        closed: () => void events.push("closed"),
      };
    },
  });
  let read = 0;
  const client = {
    opened: Promise.resolve(),
    send: (message: unknown) => socket.deliver(message),
    async next() {
      await until(() => socket.sent.length > read);
      return socket.sent[read++]!;
    },
  } as unknown as Client;
  const { reply } = await shake(client, { mode: "resume", deviceSecret: secret }, HS);
  expect(reply.type).toBe("welcome");
  await new Promise((resolve) => setImmediate(resolve));
  return { socket, connection, events, release: () => release() };
}

const small: BacklogLimits = {
  pauseBytes: 10_000,
  maxBytes: 20_000,
  pauseMessages: 3,
  maxMessages: 6,
  maxOutboundBytes: 1000,
};

describe("link connection backlog", () => {
  it("derives its limits from the protocol's message size", () => {
    expect(BACKLOG_LIMITS.pauseBytes).toBeGreaterThanOrEqual(2 * protocol.maxMessageBytes);
    expect(BACKLOG_LIMITS.maxBytes).toBeGreaterThan(BACKLOG_LIMITS.pauseBytes);
    expect(BACKLOG_LIMITS.maxMessages).toBeGreaterThan(BACKLOG_LIMITS.pauseMessages);
  });

  it("pauses reading at the message high-water mark and resumes once drained, in order", async () => {
    const { socket, events, release } = await authenticated(small);
    socket.deliver(ping(1));
    socket.deliver(ping(2));
    expect(socket.paused).toBe(false);
    socket.deliver(ping(3));
    expect(socket.paused).toBe(true);
    // What the socket had already read still arrives, and is kept.
    socket.deliver(ping(4));
    release();
    await until(() => events.length === 4);
    expect(events).toEqual(["ping 1", "ping 2", "ping 3", "ping 4"]);
    expect(socket.paused).toBe(false);
    expect(socket.closeCode).toBeNull();
  });

  it("pauses at the byte high-water mark", async () => {
    const { socket } = await authenticated(small);
    socket.deliver({ type: "from.the.future", padding: "x".repeat(small.pauseBytes) });
    expect(socket.paused).toBe(true);
  });

  it("closes with too-large past the hard message limit", async () => {
    const { socket } = await authenticated(small);
    for (let i = 0; i <= small.maxMessages; i++) socket.deliver(ping(i));
    expect(socket.closeCode).toBe(CLOSE_CODES.tooLarge);
    expect(socket.sent.at(-1)).toMatchObject({ type: "error", code: "too-large" });
    expect(socket.paused).toBe(false); // so that the closing handshake can be read
  });

  it("closes with too-large past the hard byte limit", async () => {
    const { socket } = await authenticated(small);
    socket.deliver({ type: "from.the.future", padding: "x".repeat(small.maxBytes) });
    expect(socket.closeCode).toBe(CLOSE_CODES.tooLarge);
  });

  it("closes a peer that does not read what it is sent", async () => {
    const { socket, connection } = await authenticated(small);
    const before = socket.sent.length;
    socket.bufferedAmount = small.maxOutboundBytes + 1;
    connection.send({ type: "pong", sentMs: 1, pcMs: 1 });
    expect(socket.sent.length).toBe(before);
    expect(socket.closeCode).toBe(CLOSE_CODES.internal);
  });
});

describe("link connection close", () => {
  it("handles what arrived before the peer closed, then reports the close", async () => {
    const { socket, events, release } = await authenticated();
    socket.deliver(ping(1));
    socket.deliver({ type: "unpair" });
    socket.peerCloses();
    release();
    await until(() => events.includes("closed"));
    expect(events).toEqual(["ping 1", "unpair", "closed"]);
  });

  it("drops what is waiting when this side closes", async () => {
    const { socket, connection, events, release } = await authenticated();
    socket.deliver(ping(1));
    socket.deliver(ping(2));
    await new Promise((resolve) => setImmediate(resolve));
    connection.close(CLOSE_CODES.replaced);
    socket.peerCloses();
    release();
    await until(() => events.includes("ping 1"));
    await new Promise((resolve) => setImmediate(resolve));
    expect(events).not.toContain("ping 2");
    expect(events).toContain("closed");
  });
});
