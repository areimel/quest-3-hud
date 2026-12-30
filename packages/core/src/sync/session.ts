// The PC's side of a link after the handshake (protocol 5.8, 7, 9). No sockets: the server
// feeds `receive` and writes what `send` gets.
import { CLOSE_CODES, protocol } from "@quest3hud/schema/contract";
import type { ErrorCode } from "@quest3hud/schema/contract";
import { ERROR_CLOSE_CODES } from "@quest3hud/schema/link/messages";
import type { LinkMessage, SyncDocsMessage, SyncManifestMessage } from "@quest3hud/schema/link/messages";
import { diffManifests, manifestFromWire, manifestToWire } from "@quest3hud/schema/link/revisions";
import { withStoreLock } from "../ops/context.ts";
import type { ChangeEvent, Logger, RejectedDocument } from "../ops/context.ts";
import type { ApplyResult } from "../store/documentSync.ts";
import type { SqliteDocumentStore } from "../store/documents.ts";
import type { FilePictureStore } from "../store/pictures.ts";
import { createChangeQueue } from "./changes.ts";
import { readSessionValue } from "./incoming.ts";
import { createOutbox } from "./outbox.ts";
import { createCountdown, systemTimers } from "./timers.ts";
import type { Timers } from "./timers.ts";
import { missingPictures } from "./wantedPictures.ts";

/** Local changes wait for this much quiet (7.3). */
export const COALESCE_MS = 250;

export interface SyncStatus {
  phase: "syncing" | "live";
  lastSyncMs: number | null;
  /** Documents the headset refused, or too large to send. */
  rejected: RejectedDocument[];
}

export interface SyncSessionDeps {
  store: SqliteDocumentStore;
  pictures: FilePictureStore;
  /** PC clock = link time. */
  now(): number;
  /** May be called at any time until dispose. */
  send(message: LinkMessage): void;
  close(code: number, reason: string): void;
  /** Ids and counts only. */
  log: Logger;
  headsetId: string;
  onStatus(status: SyncStatus): void;
  /** The headset sent `unpair`; runs before the close with 4410. */
  onUnpair?(): void | Promise<void>;
  timers?: Timers;
}

export interface SyncSession {
  /** Once, right after `welcome` was sent. */
  start(): void;
  /** Every later message, in arrival order; await each before the next. */
  receive(message: LinkMessage): Promise<void>;
  dispose(): void;
}

export function createSyncSession(deps: SyncSessionDeps): SyncSession {
  const { store, log } = deps;
  const timers = deps.timers ?? systemTimers;
  const changes = createChangeQueue();
  const wanted = new Set<string>();
  let ended = false;
  let collecting = false; // from the moment our manifest is read
  let sentDone = false;
  let receivedDone = false;
  let live = false;
  let lastSyncMs: number | null = null;
  let unsubscribe = () => {};
  let queue: Promise<unknown> = Promise.resolve();

  const send = (message: LinkMessage) => {
    if (!ended) deps.send(message);
  };

  const report = () => {
    if (ended) return;
    deps.onStatus({ phase: live ? "live" : "syncing", lastSyncMs, rejected: outbox.rejected });
  };

  const synced = () => {
    lastSyncMs = deps.now();
    report();
  };

  const outbox = createOutbox({
    send,
    log,
    timers,
    ackOverdue: (seq) => {
      log.warn("No acknowledgement in time.", { headset: deps.headsetId, seq });
      fail("timeout", "No acknowledgement in time.");
    },
    rejectedChanged: report,
  });

  const silence = createCountdown(timers, protocol.deadAfterMs, () =>
    fail("timeout", "Nothing was received."),
  );
  const quiet = createCountdown(timers, COALESCE_MS, () => {
    enqueue(flush).catch(broken);
  });

  function dispose(): void {
    ended = true;
    silence.stop();
    quiet.stop();
    outbox.stop();
    unsubscribe();
  }

  function end(code: number, reason: string): void {
    if (ended) return;
    dispose();
    deps.close(code, reason);
  }

  function fail(code: ErrorCode, message: string): void {
    send({ type: "error", code, message });
    end(ERROR_CLOSE_CODES[code], code);
  }

  function broken(error: unknown): void {
    if (ended) return;
    // Only the error's name: its message could quote a document.
    log.error("Sync failed.", { error: error instanceof Error ? error.name : "unknown" });
    fail("internal", "Sync failed on the PC.");
  }

  /** Work that reads the store and sends runs one piece at a time, so messages keep their order. */
  function enqueue(work: () => Promise<void>): Promise<void> {
    const result = queue.then(() => (ended ? undefined : work()));
    queue = result.catch(() => {});
    return result;
  }

  async function flush(): Promise<void> {
    const groups = changes.take();
    if (!groups.length) return;
    const docs = await store.readForSend(groups.flat());
    if (ended) return;
    outbox.send(groups.map((ids) => docs.filter((doc) => ids.includes(doc.id))));
  }

  function onChange(event: ChangeEvent): void {
    // Remote changes are never echoed; edits before our manifest is read are part of it.
    if (event.origin !== "local" || !collecting) return;
    changes.add(event.ids);
    quiet.restart();
  }

  async function answerManifest(message: SyncManifestMessage): Promise<void> {
    if (collecting) return log.warn("A second manifest was ignored.");
    collecting = true;
    const theirs = manifestFromWire(message.docs);
    const mine = await store.manifest(theirs);
    if (ended) return;
    send({ type: "sync.manifest", docs: manifestToWire(mine) });
    const plan = diffManifests(mine, theirs);
    const docs = await store.readForSend(plan.send);
    if (ended) return;
    const count = outbox.send(docs.map((doc) => [doc]));
    send({ type: "sync.done", count });
    sentDone = true;
    log.info("Sent the documents the headset lacked.", { count });
  }

  async function askForPictures(): Promise<void> {
    const ids = (await missingPictures(store, deps.pictures)).filter((id) => !wanted.has(id));
    for (const id of ids) wanted.add(id);
    for (let from = 0; from < ids.length; from += protocol.maxWantedPictures) {
      send({ type: "pictures.want", ids: ids.slice(from, from + protocol.maxWantedPictures) });
    }
  }

  async function completeSync(): Promise<void> {
    if (live || !sentDone || !receivedDone) return;
    await withStoreLock(store, () => store.dropPlaceholderNoteLists());
    live = true;
    synced();
    await askForPictures();
  }

  async function apply(message: SyncDocsMessage): Promise<void> {
    let results: ApplyResult[];
    try {
      // A refused delete (`kept`) raises a "local" change event, which sends the copy back.
      results = await withStoreLock(store, () => store.applyRemote(message.docs));
    } catch {
      results = message.docs.map(({ id, rev }) => ({
        id,
        rev,
        outcome: "rejected",
        code: "storage-failed",
        message: "could not be saved",
      }));
    }
    // What we had sent or had refused of these is outdated now.
    for (const result of results) if (result.outcome === "applied") outbox.applied(result.id);
    const rejected = results.flatMap((result) =>
      result.outcome === "rejected"
        ? [{ id: result.id, rev: result.rev, code: result.code, message: result.message.slice(0, protocol.maxRejectMessageLength) }]
        : [],
    );
    for (const { id, code } of rejected) log.warn("Rejected a document.", { id, code });
    if (rejected.length) send({ type: "sync.reject", seq: message.seq, docs: rejected });
    send({ type: "sync.ack", seq: message.seq });
    if (!live) return;
    synced();
    if (message.docs.some((doc) => doc.id.startsWith("scan/"))) await enqueue(askForPictures);
  }

  async function handle(message: LinkMessage): Promise<void> {
    switch (message.type) {
      case "ping":
        return send({ type: "pong", sentMs: message.sentMs, pcMs: deps.now() });
      case "sync.manifest":
        await enqueue(() => answerManifest(message));
        return enqueue(completeSync);
      case "sync.docs":
        return apply(message);
      case "sync.done":
        receivedDone = true;
        return enqueue(completeSync);
      case "sync.ack":
        if (outbox.ack(message.seq) && live && outbox.pendingAcks === 0) synced();
        return;
      case "sync.reject":
        return outbox.reject(message);
      case "unpair":
        await deps.onUnpair?.();
        return end(CLOSE_CODES.unpaired, "unpaired");
      case "error":
        return log.warn("The headset reported an error.", { code: message.code });
      default:
        // Handshake messages and those only the PC sends.
        return;
    }
  }

  return {
    start() {
      if (ended) return;
      unsubscribe = store.onChange(onChange);
      silence.restart();
      report();
    },
    async receive(value) {
      if (ended) return;
      silence.restart();
      const incoming = readSessionValue(value);
      if (incoming.kind === "ignore") return;
      if (incoming.kind === "error") return fail(incoming.code, "A message was not understood.");
      try {
        await handle(incoming.message);
      } catch (error) {
        broken(error);
      }
    },
    dispose,
  };
}
