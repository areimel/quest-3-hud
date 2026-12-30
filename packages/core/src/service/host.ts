// Becoming the host: lock, context, socket, and the way down again.
import { rmSync } from "node:fs";
import { createConnection } from "node:net";

import type { LinkStatus, OpContext } from "../ops/context.ts";
import type { ServiceClient } from "./client.ts";
import { createLocalClient } from "./local.ts";
import type { LocalClient, Registry } from "./local.ts";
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
  /** Called as closing begins: stops work that would not end by itself, such as chat replies. */
  quiesce?(): Promise<void> | void;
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
  /**
   * How long `close` waits for running operations that change nothing, and before it hangs up
   * on other processes. Default 2000.
   */
  graceMs?: number;
  /**
   * How long `close` waits for running operations that change something (an export, a paid-for
   * description). Default 30000. A handover to another program waits only `graceMs`.
   */
  writeGraceMs?: number;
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

/** Runs every step even when one throws, then returns the first error, wrapped. */
async function runAll(steps: (() => unknown)[]): Promise<{ error: unknown } | undefined> {
  let failed: { error: unknown } | undefined;
  for (const step of steps) {
    try {
      await step();
    } catch (error) {
      failed ??= { error };
    }
  }
  return failed;
}

/** Throws HostRunningError when there is a host already. */
export async function startHost(options: StartHostOptions): Promise<Host> {
  const paths = options.paths ?? resolvePaths();
  ensurePrivateDir(paths.data);
  ensurePrivateDir(paths.runtime);
  const release = acquireLock(paths.lock);
  if (!release) throw new HostRunningError();

  let parts: HostParts | undefined;
  let local: LocalClient | undefined;
  let server: Awaited<ReturnType<typeof listen>> | undefined;
  try {
    // A host of another database may share the runtime folder; only a dead socket is removed.
    if (await answers(paths.socket)) throw new HostRunningError();
    rmSync(paths.socket, { force: true });
    parts = await options.createContext({ paths });

    let closing: Promise<void> | undefined;
    let done = () => {};
    const closed = new Promise<void>((resolve) => (done = resolve));
    const close = (handingOver = false) => (closing ??= shutDown(handingOver));
    local = createLocalClient({
      context: parts.context,
      registry: options.registry,
      onLinkStatus: parts.onLinkStatus?.bind(parts),
      onMutation: parts.onMutation?.bind(parts),
      close: () => close(),
    });
    const handover = parts.canHandOver ? () => void close(true).catch(() => {}) : undefined;
    const listening = (server = await listen(paths.socket, local, handover));
    writeHostFile(paths.hostFile, paths.socket);

    const signals = options.handleSignals === false ? [] : (["SIGINT", "SIGTERM"] as const);
    const onSignal = (signal: NodeJS.Signals) => {
      void close().finally(() => process.kill(process.pid, signal));
    };
    for (const signal of signals) process.once(signal, onSignal);

    const shutDown = async (handingOver: boolean) => {
      for (const signal of signals) process.off(signal, onSignal);
      const graceMs = options.graceMs ?? 2000;
      // The program taking over gives up if the lock is held for long.
      const writeGraceMs = handingOver ? graceMs : (options.writeGraceMs ?? 30_000);
      // First: new operations are refused from this moment, not after the steps below.
      const drained = local?.drain(graceMs, writeGraceMs);
      const failed = await runAll([
        () => parts?.quiesce?.(),
        // Together: the socket stops taking connections at once, whatever is still running.
        async () => {
          const ended = await Promise.allSettled([
            listening.close(graceMs),
            drained,
          ]);
          for (const result of ended) if (result.status === "rejected") throw result.reason;
        },
        () => local?.dispose(),
        () => rmSync(paths.hostFile, { force: true }),
        () => parts?.dispose(),
        // Last: until here this process may still hold the database.
        release,
      ]);
      done();
      if (failed) throw failed.error;
    };

    return { paths, client: local, close, closed };
  } catch (error) {
    // The reason setup failed matters more than a failure to tidy up after it.
    await runAll([
      () => server?.close(0),
      () => local?.dispose(),
      () => parts?.dispose(),
      release,
    ]);
    throw error;
  }
}
