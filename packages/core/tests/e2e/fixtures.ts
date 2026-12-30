// A PC as it really runs (real context, real socket, link on 127.0.0.1) and helpers to wait for it.
import { isDeepStrictEqual } from "node:util";

import { allOps, createRegistry } from "../../src/ops/registry.ts";
import { createCompanionContext } from "../../src/service/compose.ts";
import type { CompanionOptions } from "../../src/service/compose.ts";
import type { ServiceClient } from "../../src/service/client.ts";
import { connectToHost } from "../../src/service/connect.ts";
import { startHost } from "../../src/service/host.ts";
import type { Host, HostParts } from "../../src/service/host.ts";
import { SimulatedHeadset } from "../../src/sim/headset.ts";
import type { HeadsetOptions } from "../../src/sim/headset.ts";
import { tempHome } from "../service/fixtures.ts";

export const registry = createRegistry(allOps);

export async function waitFor<T>(
  condition: () => T | Promise<T>,
  ms = 4000,
): Promise<NonNullable<T>> {
  const deadline = Date.now() + ms;
  let last: unknown;
  do {
    try {
      const value = await condition();
      if (value) return value as NonNullable<T>;
      last = undefined;
    } catch (error) {
      last = error;
    }
    await new Promise((resolve) => setTimeout(resolve, 10));
  } while (Date.now() < deadline);
  throw last ?? new Error(`Still not true after ${ms} ms: ${condition}`);
}

/** Lets the clock move on, so that the next edit is strictly newer. */
export async function tick(): Promise<void> {
  const from = Date.now();
  await waitFor(() => Date.now() > from + 2);
}

export interface Pc {
  host: Host;
  client: ServiceClient;
  /** The host's own parts, for reading revisions that no operation shows. */
  parts: HostParts;
  port: number;
  /** Starts an offer and returns it. */
  offer(): Promise<{ uri: string; code: string; port: number }>;
}

export function createRig() {
  const temp = tempHome();
  const pcs: Pc[] = [];
  const headsets: SimulatedHeadset[] = [];
  const clients: ServiceClient[] = [];
  let port = 0;

  async function client(): Promise<ServiceClient> {
    const connected = await connectToHost(temp.paths);
    if (!connected) throw new Error("no host");
    clients.push(connected);
    return connected;
  }

  return {
    temp,
    client,
    /** A second call after `close` restarts the PC on the same folder and port. */
    async pc(options: Partial<CompanionOptions> = {}): Promise<Pc> {
      const create = createCompanionContext({
        cipher: null,
        env: {},
        hostName: "Test PC",
        link: { listenHost: "127.0.0.1", port, addresses: () => ["127.0.0.1"] },
        ...options,
      });
      let parts: HostParts | undefined;
      const host = await startHost({
        paths: temp.paths,
        registry,
        handleSignals: false,
        graceMs: 100,
        createContext: async (env) => (parts = await create(env)),
      });
      const c = await client();
      port = (await c.invoke("link.status")).output.port;
      const pc: Pc = {
        host,
        client: c,
        parts: parts!,
        port,
        offer: async () => (await c.invoke("pair.start")).output,
      };
      pcs.push(pc);
      return pc;
    },
    headset(options: HeadsetOptions = {}): SimulatedHeadset {
      const headset = new SimulatedHeadset(options);
      headsets.push(headset);
      return headset;
    },
    async cleanUp(): Promise<void> {
      await Promise.all(headsets.map((headset) => headset.disconnect()));
      await Promise.all(clients.map((c) => c.close()));
      for (const pc of pcs) await pc.host.close();
      temp.remove();
    },
  };
}

export type Rig = ReturnType<typeof createRig>;

export async function pair(pc: Pc, headset: SimulatedHeadset): Promise<void> {
  await headset.pairWithUri((await pc.offer()).uri);
  await headset.waitForIdle();
}

/**
 * Throws unless both ends hold the same documents: the same ids, bodies and revisions. Untouched
 * documents (t = 0) name the side that made them, so only their bodies are compared.
 */
export async function expectConverged(pc: Pc, headset: SimulatedHeadset): Promise<void> {
  const { store } = pc.parts.context;
  const kinds = ["profile", "notes", "timer", "weather", "prefs", "scan"] as const;
  const mine = (await Promise.all(kinds.map((kind) => store.list(kind)))).flat();
  const theirs = headset.documents().filter((doc) => !doc.deleted);
  const show = (docs: { id: string; rev: { t: number; d: string }; body?: unknown }[]) =>
    Object.fromEntries(
      docs.map(({ id, rev, body }) => [id, { rev: rev.t === 0 ? 0 : `${rev.t}/${rev.d}`, body }]),
    );
  const a = show(mine);
  const b = show(theirs);
  if (!isDeepStrictEqual(a, b)) {
    const ids = [...new Set([...Object.keys(a), ...Object.keys(b)])];
    const differing = ids.filter((id) => !isDeepStrictEqual(a[id], b[id]));
    throw new Error(
      `Differing: ${differing.map((id) => `${id} pc=${JSON.stringify(a[id])} hs=${JSON.stringify(b[id])}`).join("; ")}`,
    );
  }
}
