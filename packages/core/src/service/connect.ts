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

/** How to start a headless host, e.g. `hud service`. It inherits this environment. */
export interface SpawnCommand {
  command: string;
  args: string[];
  env?: Record<string, string>;
}

export type ConnectOptions = { paths?: ServicePaths; timeoutMs?: number } & (
  | /** Host in this process when nothing else does: the desktop app and `hud service`. */
  (Omit<StartHostOptions, "paths"> & { spawn?: never })
  | /** Never host here; start a detached host: the CLI and the MCP server. */
  { spawn: SpawnCommand; createContext?: never }
);

/** A client of the running host, or null when none answers. */
export async function connectToHost(
  paths: ServicePaths = resolvePaths(),
): Promise<ServiceClient | null> {
  // The host may have been started with another XDG_RUNTIME_DIR, or none.
  const recorded = readHostFile(paths.hostFile);
  for (const socket of new Set([paths.socket, ...(recorded ? [recorded] : [])])) {
    const client = await connectSocket(socket);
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

/**
 * Joins the running host, or makes one. When several processes start at once, one takes the
 * lock and the others connect to it. `role` on the result says which this process became.
 */
export async function connectOrHost(options: ConnectOptions): Promise<ServiceClient> {
  const paths = options.paths ?? resolvePaths();
  const deadline = Date.now() + (options.timeoutMs ?? 10_000);
  let child: ReturnType<typeof startDetached> | undefined;

  for (;;) {
    const client = await connectToHost(paths);
    if (client) return client;
    if (options.spawn) {
      child ??= startDetached(options.spawn);
      if (child.error) {
        throw new OpError("unavailable", `Could not start the HUD service: ${child.error.message}`);
      }
    } else {
      try {
        return (await startHost({ ...options, paths })).client;
      } catch (error) {
        // Another process holds the lock and is about to listen.
        if (!(error instanceof HostRunningError)) throw error;
      }
    }
    if (Date.now() >= deadline) break;
    await sleep(50);
  }
  const exit = child?.exit === undefined ? "" : ` It exited with code ${child.exit}.`;
  throw new OpError("unavailable", `The HUD service did not answer in time.${exit}`);
}
