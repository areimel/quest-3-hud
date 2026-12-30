// Closing a host: what it waits for, what it refuses, and that every cleanup step runs.
import { existsSync, mkdirSync, rmSync } from "node:fs";
import { setTimeout as sleep } from "node:timers/promises";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { z } from "zod";

import { createRegistry } from "../../src/ops/registry.ts";
import { defineOp, defineOps } from "../../src/ops/types.ts";
import { connectToHost } from "../../src/service/connect.ts";
import { startHost } from "../../src/service/host.ts";
import type { Host, HostParts, StartHostOptions } from "../../src/service/host.ts";
import { createContext, tempHome } from "./fixtures.ts";

/** Holds the operations until the test lets them go. */
let gate: { promise: Promise<void>; resolve(): void };

function newGate() {
  let resolve = () => {};
  return { promise: new Promise<void>((done) => (resolve = done)), resolve: () => resolve() };
}
/** What happened, in order. */
let trail: string[];

const gated = <const N extends `${string}.${string}`>(name: N, mutates: boolean) =>
  defineOp({
    name,
    summary: "Waits for the test.",
    input: z.object({}),
    output: z.object({}),
    mutates,
    destructive: false,
    slow: true,
    async run() {
      await gate.promise;
      trail.push(name);
      return {};
    },
  });

const registry = createRegistry(
  defineOps(gated("gate.write", true), gated("gate.read", false)),
  [],
);

let temp: ReturnType<typeof tempHome>;
const hosts: Host[] = [];

beforeEach(() => {
  temp = tempHome();
  gate = newGate();
  trail = [];
});

afterEach(async () => {
  gate.resolve();
  await Promise.all(hosts.splice(0).map((host) => host.close().catch(() => {})));
  temp.remove();
});

async function host(options: Partial<StartHostOptions> = {}, parts: Partial<HostParts> = {}) {
  const started = await startHost({
    paths: temp.paths,
    registry,
    graceMs: 30,
    writeGraceMs: 5000,
    handleSignals: false,
    ...options,
    createContext: async (env) => ({
      ...(await createContext(env)),
      dispose: () => void trail.push("dispose"),
      ...parts,
    }),
  });
  hosts.push(started);
  return started;
}

describe("closing with operations under way", () => {
  it("waits for a changing operation before disposing", async () => {
    const h = await host();
    const call = h.client.invoke("gate.write");
    const closed = h.close();
    await sleep(120);
    expect(trail).toEqual([]);
    gate.resolve();
    await closed;
    await call;
    expect(trail).toEqual(["gate.write", "dispose"]);
  });

  it("still waits for one whose caller stopped waiting", async () => {
    const h = await host();
    const abort = new AbortController();
    const call = h.client.invoke("gate.write", {}, { signal: abort.signal });
    abort.abort();
    await expect(call).rejects.toMatchObject({ code: "unavailable" });
    const closed = h.close();
    await sleep(120);
    expect(trail).toEqual([]);
    gate.resolve();
    await closed;
    expect(trail).toEqual(["gate.write", "dispose"]);
  });

  it("waits only briefly for one that changes nothing", async () => {
    const h = await host();
    void h.client.invoke("gate.read").catch(() => {});
    await h.close();
    expect(trail).toEqual(["dispose"]);
  });

  it("gives up on a changing one after its grace time", async () => {
    const h = await host({ writeGraceMs: 80 });
    void h.client.invoke("gate.write").catch(() => {});
    await h.close();
    expect(trail).toEqual(["dispose"]);
  });

  it("refuses new operations once closing has begun", async () => {
    const h = await host();
    const running = h.client.invoke("gate.write");
    const closed = h.close();
    await expect(h.client.invoke("gate.read")).rejects.toMatchObject({
      code: "unavailable",
      message: "The HUD service is closing.",
    });
    gate.resolve();
    await Promise.all([running, closed]);
  });

  it("stops long work first", async () => {
    const h = await host({}, { quiesce: () => gate.resolve() });
    const call = h.client.invoke("gate.write");
    await h.close();
    await call;
    expect(trail).toEqual(["gate.write", "dispose"]);
  });

  it("does not make a handover wait for the long grace", async () => {
    await host({}, { canHandOver: true });
    const other = await connectToHost(temp.paths);
    void other!.invoke("gate.write").catch(() => {});
    await other!.describeOps();
    await other!.requestHandover();
    await hosts[0]!.closed;
    expect(trail).toEqual(["dispose"]);
    await other!.close();
  });
});

describe("cleanup that fails", () => {
  /** A folder where the host file was: removing it throws. */
  const breakHostFile = () => {
    rmSync(temp.paths.hostFile);
    mkdirSync(temp.paths.hostFile);
  };

  it("still disposes and releases the lock", async () => {
    const h = await host();
    breakHostFile();
    await expect(h.close()).rejects.toMatchObject({ code: "ERR_FS_EISDIR" });
    await h.closed;
    expect(trail).toEqual(["dispose"]);
    expect(existsSync(temp.paths.socket)).toBe(false);
    rmSync(temp.paths.hostFile, { recursive: true });
    await host();
  });

  it("surfaces the first of several errors", async () => {
    const h = await host(
      {},
      {
        quiesce: () => {
          throw new Error("first");
        },
        dispose: () => {
          trail.push("dispose");
          throw new Error("second");
        },
      },
    );
    await expect(h.close()).rejects.toThrow("first");
    expect(trail).toEqual(["dispose"]);
    hosts.length = 0;
    await (await startHost({ paths: temp.paths, registry, createContext })).close();
  });
});
