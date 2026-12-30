// Becoming the host: lock, context, socket, and the way down again.
import { rmSync } from "node:fs";
import { createConnection } from "node:net";

import type { LinkStatus, OpContext } from "../ops/context.ts";
import type { ServiceClient } from "./client.ts";
import { createLocalClient } from "./local.ts";
import type { Registry } from "./local.ts";
import { acquireLock, ensurePrivateDir, writeHostFile } from "./lock.ts";
import { resolvePaths } from "./paths.ts";
import type { ServicePaths } from "./paths.ts";
import { listen } from "./server.ts";

/** What the integrator builds for the host. */
export interface HostParts {
  /** A plain object. `emit` is replaced for each call. */
  context: OpContext;
  /** Pushes link status to every client. */
  onLinkStatus?(listener: (status: LinkStatus) => void): () => void;
  /** Changing operations the context ran by itself (the assistant's tools). */
  onMutation?(listener: (name: string) => void): () => void;
  /** This host may be asked to close so that another program can host. */
  canHandOver?: boolean;
  /** Closes the link server, the store and the rest. */
  dispose(): Promise<void> | void;
}

/** Called only once this process holds the lock, so it alone opens the database. */
export type CreateContext = (env: { paths: ServicePaths }) => Promise<HostParts> | HostParts;

export interface StartHostOptions {
  paths?: ServicePaths;
  createContext: CreateContext;
  registry: Registry;
  /** Shut down on SIGINT and SIGTERM, then let the signal take its course. Default true. */
  handleSignals?: boolean;
  /** How long `close` waits for running operations. Default 2000. */
  graceMs?: number;
}

export interface Host {
  paths: ServicePaths;
  client: ServiceClient;
  /** Safe to call twice. */
  close(): Promise<void>;
  /** Resolves when the host has shut down, however that came about. */
  closed: Promise<void>;
}

export class HostRunningError extends Error {
  constructor() {
    super("Another process is already hosting the HUD service.");
    this.name = "HostRunningError";
  }
}

function answers(socketPath: string): Promise<boolean> {
  return new Promise((resolve) => {
    const probe = createConnection(socketPath);
    probe.on("connect", () => {
      probe.destroy();
      resolve(true);
    });
    probe.on("error", () => resolve(false));
  });
}

/** Throws HostRunningError when there is a host already. */
export async function startHost(options: StartHostOptions): Promise<Host> {
  const paths = options.paths ?? resolvePaths();
  ensurePrivateDir(paths.data);
  ensurePrivateDir(paths.runtime);
  const release = acquireLock(paths.lock);
  if (!release) throw new HostRunningError();

  let parts: HostParts | undefined;
  let local: ReturnType<typeof createLocalClient> | undefined;
  let server: Awaited<ReturnType<typeof listen>> | undefined;
  try {
    // A host of another database may share the runtime folder; only a dead socket is removed.
    if (await answers(paths.socket)) throw new HostRunningError();
    rmSync(paths.socket, { force: true });
    parts = await options.createContext({ paths });

    let closing: Promise<void> | undefined;
    let done = () => {};
    const closed = new Promise<void>((resolve) => (done = resolve));
    const close = () => (closing ??= shutDown());
    local = createLocalClient({
      context: parts.context,
      registry: options.registry,
      onLinkStatus: parts.onLinkStatus?.bind(parts),
      onMutation: parts.onMutation?.bind(parts),
      close,
    });
    const handover = parts.canHandOver ? () => void close().catch(() => {}) : undefined;
    const listening = (server = await listen(paths.socket, local, handover));
    writeHostFile(paths.hostFile, paths.socket);

    const signals = options.handleSignals === false ? [] : (["SIGINT", "SIGTERM"] as const);
    const onSignal = (signal: NodeJS.Signals) => {
      void close().finally(() => process.kill(process.pid, signal));
    };
    for (const signal of signals) process.once(signal, onSignal);

    const shutDown = async () => {
      for (const signal of signals) process.off(signal, onSignal);
      try {
        await listening.close(options.graceMs ?? 2000);
        local?.dispose();
        rmSync(paths.hostFile, { force: true });
        await parts?.dispose();
      } finally {
        release();
        done();
      }
    };

    return { paths, client: local, close, closed };
  } catch (error) {
    await server?.close(0);
    local?.dispose();
    try {
      await parts?.dispose();
    } finally {
      release();
    }
    throw error;
  }
}
