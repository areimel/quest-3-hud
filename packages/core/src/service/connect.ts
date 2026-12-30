// The one entry point of the desktop app, `hud` and the MCP server.
import { spawn } from "node:child_process";
import { setTimeout as sleep } from "node:timers/promises";

import { OpError } from "../ops/errors.ts";
import type { ServiceClient } from "./client.ts";
import { HostRunningError, startHost } from "./host.ts";
import type { StartHostOptions } from "./host.ts";
import { readHostFile } from "./lock.ts";
import { resolvePaths } from "./paths.ts";
import type { ServicePaths } from "./paths.ts";
import { connectSocket } from "./socket-client.ts";
import type { SocketClient, WaitOptions } from "./socket-client.ts";

/** How to start a headless host, e.g. `hud service`. It inherits this environment. */
export interface SpawnCommand {
  command: string;
  args: string[];
  env?: Record<string, string>;
}

export type ConnectOptions = {
  paths?: ServicePaths;
  timeoutMs?: number;
  /** Gives up on joining. A host already being made here is finished, then closed. */
  signal?: AbortSignal;
} & (
  | /** Host in this process when nothing else does: the desktop app and `hud service`. */
  (Omit<StartHostOptions, "paths"> & {
      spawn?: never;
      /** Ask a running host that cannot encrypt to close, and host in its place. */
      preferHost?: boolean;
    })
  | /** Never host here; start a detached host: the CLI and the MCP server. */
  { spawn: SpawnCommand; createContext?: never; preferHost?: never }
);

/** A client of the running host, or null when none answers. */
export async function connectToHost(
  paths: ServicePaths = resolvePaths(),
  wait: WaitOptions = {},
): Promise<SocketClient | null> {
  // The host may have been started with another XDG_RUNTIME_DIR, or none.
  const recorded = readHostFile(paths.hostFile);
  for (const socket of new Set([paths.socket, ...(recorded ? [recorded] : [])])) {
    const client = await connectSocket(socket, wait);
    if (client) return client;
  }
  return null;
}

function startDetached({ command, args, env }: SpawnCommand) {
  const state: { error?: Error; exit?: number | null } = {};
  const child = spawn(command, args, {
    detached: true,
    stdio: "ignore",
    env: { ...process.env, ...env },
  });
  child.on("error", (error) => (state.error = error));
  child.on("exit", (code) => (state.exit = code));
  child.unref();
  return state;
}

const cancelled = () => new OpError("unavailable", "Cancelled.");
const unanswered = (more = "") =>
  new OpError("unavailable", `The HUD service did not answer in time.${more}`);

/**
 * Joins the running host, or makes one. When several processes start at once, one takes the
 * lock and the others connect to it. `role` on the result says which this process became.
 */
export async function connectOrHost(options: ConnectOptions): Promise<ServiceClient> {
  const { signal } = options;
  const paths = options.paths ?? resolvePaths();
  const deadline = Date.now() + (options.timeoutMs ?? 10_000);
  /** What is left of the deadline, for one wait on the host. */
  const wait = (): WaitOptions => ({ timeoutMs: Math.max(1, deadline - Date.now()), signal });
  let child: ReturnType<typeof startDetached> | undefined;

  for (;;) {
    const { timeoutMs } = wait();
    const client = await connectToHost(paths, { timeoutMs: Math.min(timeoutMs!, 5000), signal });
    if (client) {
      if (!options.preferHost) return client;
      let leaving: boolean;
      try {
        leaving = await client.requestHandover(wait());
      } catch {
        await client.close();
        if (signal?.aborted) throw cancelled();
        if (Date.now() >= deadline) throw unanswered();
        // A host that went away while being asked counts as agreeing: look again.
        leaving = true;
      }
      if (!leaving) return client;
      await client.close();
    }
    if (signal?.aborted) throw cancelled();
    if (options.spawn) {
      child ??= startDetached(options.spawn);
      if (child.error) {
        throw new OpError("unavailable", `Could not start the HUD service: ${child.error.message}`);
      }
    } else {
      try {
        const host = await startHost({ ...options, paths });
        if (!signal?.aborted) return host.client;
        await host.close();
        throw cancelled();
      } catch (error) {
        // Another process holds the lock and is about to listen.
        if (!(error instanceof HostRunningError)) throw error;
      }
    }
    if (Date.now() >= deadline) break;
    await sleep(50, undefined, { signal }).catch(() => {
      throw cancelled();
    });
  }
  throw unanswered(child?.exit === undefined ? "" : ` It exited with code ${child.exit}.`);
}
