// A host that stops answering must not hold up the program that found it, and a socket that
// cannot be made private must not be left listening.
import { createServer } from "node:net";
import type { Server, Socket } from "node:net";
import { afterEach, beforeEach, describe, expect, it } from "vitest";

import { connectOrHost } from "../../src/service/connect.ts";
import { ensurePrivateDir } from "../../src/service/lock.ts";
import { protocolVersion } from "../../src/service/protocol.ts";
import { createContext, registry, tempHome } from "./fixtures.ts";

let temp: ReturnType<typeof tempHome>;
let other: Server | undefined;
const sockets = new Set<Socket>();

/** A host that says hello (or not) and then nothing. */
async function stalledHost(greets: boolean) {
  ensurePrivateDir(temp.paths.runtime);
  let asked = () => {};
  const received = new Promise<void>((resolve) => (asked = resolve));
  other = createServer((socket) => {
    sockets.add(socket);
    socket.on("error", () => {});
    socket.on("data", (chunk) => {
      const text = String(chunk);
      if (greets && text.includes('"hello"')) {
        socket.write(`{"type":"hello","protocol":${protocolVersion}}\n`);
      }
      if (!greets || text.includes('"handover"')) asked();
    });
  });
  await new Promise<void>((resolve) => other!.listen(temp.paths.socket, resolve));
  return { received };
}

const options = () => ({ paths: temp.paths, createContext, registry, preferHost: true });

beforeEach(() => {
  temp = tempHome();
});

afterEach(async () => {
  for (const socket of sockets) socket.destroy();
  sockets.clear();
  if (other) await new Promise((resolve) => other!.close(resolve));
  other = undefined;
  temp.remove();
});

describe("a host that stalls", () => {
  it("is given up on when it does not answer the handover", { timeout: 3000 }, async () => {
    await stalledHost(true);
    await expect(connectOrHost({ ...options(), timeoutMs: 200 })).rejects.toMatchObject({
      code: "unavailable",
      message: "The HUD service did not answer in time.",
    });
    await expect.poll(() => [...sockets].every((socket) => socket.destroyed || socket.readableEnded)).toBe(true);
  });

  it("is given up on within the deadline when it does not say hello", { timeout: 3000 }, async () => {
    await stalledHost(false);
    await expect(connectOrHost({ ...options(), timeoutMs: 200 })).rejects.toMatchObject({
      code: "unavailable",
    });
  });

  it.each([true, false])("is left when the attempt is cancelled (hello %s)", { timeout: 3000 }, async (greets) => {
    const { received } = await stalledHost(greets);
    const cancel = new AbortController();
    const joining = connectOrHost({ ...options(), signal: cancel.signal }).catch((e: unknown) => e);
    await received;
    cancel.abort();
    expect(await joining).toMatchObject({ code: "unavailable", message: "Cancelled." });
  });
});
