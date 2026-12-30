// One authenticated link: the clock, the manifests, documents both ways and keep-alive (protocol 7).
import { MESSAGE_TYPES, protocol } from "@quest3hud/schema/contract";
import { compareSendOrder, parseDocumentId } from "@quest3hud/schema/ids";
import { encodeLinkMessage, parseLinkMessage, utf8ByteLength } from "@quest3hud/schema/link/messages";
import type { LinkMessage, SyncDocEntry } from "@quest3hud/schema/link/messages";
import { diffManifests, manifestFromWire, manifestToWire } from "@quest3hud/schema/link/revisions";

import { applyIncoming, missingPictures } from "./receive.ts";
import type { Rejection } from "./receive.ts";
import type { PictureLink, PictureQueue } from "./pictures.ts";
import type { HeadsetState } from "./state.ts";
import type { LinkSocket } from "./transport.ts";

export interface SessionHooks {
  log(line: string): void;
  /** Documents that arrived, or that the headset changed in answer. */
  changed(ids: string[]): void;
  /** The PC sent `unpair`. */
  unpaired(): void;
  /** The PC rejected documents of ours. */
  rejected(docs: readonly Rejection[]): void;
}

export interface SessionOptions {
  state: HeadsetState;
  socket: LinkSocket;
  pictures: PictureQueue;
  pictureLink: PictureLink;
  hooks: SessionHooks;
  pingIntervalMs: number;
}

interface Sample {
  rtt: number;
  offset: number;
}

const { closeCodes } = protocol;
const bestOf = (samples: readonly Sample[]) => samples.reduce((a, b) => (b.rtt < a.rtt ? b : a));

export class LinkSession {
  peerDone = false;
  /** Resolves with the close code once the link is over. */
  readonly closed: Promise<number>;

  readonly #options: SessionOptions;
  readonly #acks = new Map<number, NodeJS.Timeout>();
  #samples: Sample[] = [];
  #seq = 0;
  #manifestSent = false;
  #doneSent = false;
  #handling = false;
  #ping: NodeJS.Timeout | undefined;
  #over = false;
  #resolveClosed!: (code: number) => void;

  constructor(options: SessionOptions) {
    this.#options = options;
    this.closed = new Promise((resolve) => (this.#resolveClosed = resolve));
  }

  /** True when everything sent is acknowledged and the PC's first batch has arrived. */
  get idle(): boolean {
    return (
      !this.#over && this.peerDone && this.#doneSent && !this.#handling &&
      this.#acks.size === 0 && this.#options.pictures.busy === 0
    );
  }

  /** Measures the clock, sends the manifest and then serves the link in the background. */
  async start(): Promise<void> {
    const { state, pictures, pictureLink } = this.#options;
    for (let n = 0; n < protocol.clockSamplesOnConnect; n++) await this.#sample();
    state.clockMeasured(bestOf(this.#samples).offset);
    this.#send({ type: "sync.manifest", docs: manifestToWire(state.manifest()) });
    this.#manifestSent = true;
    pictures.download(pictureLink, missingPictures(state));
    this.#ping = setInterval(() => this.#sendPing(), this.#options.pingIntervalMs);
    void this.#serve();
  }

  /** Sends local changes, all in one message where they fit. Before the manifest it carries them. */
  publish(ids: readonly string[]): void {
    if (this.#manifestSent && !this.#over) this.#sendDocs(ids);
  }

  close(code: number): void {
    if (this.#over) return;
    this.#over = true;
    clearInterval(this.#ping);
    for (const timer of this.#acks.values()) clearTimeout(timer);
    this.#options.socket.close(code);
    this.#resolveClosed(code);
  }

  unpair(): void {
    this.#send({ type: "unpair" });
    this.close(closeCodes.unpaired);
  }

  #send(message: LinkMessage): void {
    this.#options.socket.send(encodeLinkMessage(message));
  }

  #sendPing(): void {
    this.#send({ type: "ping", sentMs: this.#options.state.headsetNow() });
  }

  #addSample(sentMs: number, pcMs: number): void {
    const t1 = this.#options.state.headsetNow();
    this.#samples.push({ rtt: t1 - sentMs, offset: Math.round(pcMs - (sentMs + t1) / 2) });
    this.#samples = this.#samples.slice(-protocol.clockSamplesOnConnect);
  }

  async #sample(): Promise<void> {
    this.#sendPing();
    for (;;) {
      const received = await this.#options.socket.next(protocol.handshakeStepTimeoutMs);
      if (received.kind !== "message") {
        this.close(closeCodes.timeout);
        throw new Error("The PC did not answer a ping.");
      }
      const parsed = parseLinkMessage(received.text);
      if (parsed.ok && parsed.message.type === "pong") {
        this.#addSample(parsed.message.sentMs, parsed.message.pcMs);
        return;
      }
    }
  }

  async #serve(): Promise<void> {
    while (!this.#over) {
      const received = await this.#options.socket.next(protocol.deadAfterMs);
      if (this.#over) return;
      if (received.kind === "closed") return this.close(received.code);
      if (received.kind === "timeout") return this.close(closeCodes.timeout);
      this.#handling = true;
      try {
        this.#receive(received.text);
      } catch {
        this.#options.hooks.log("link: a message could not be handled");
        this.close(closeCodes.internal);
      }
      this.#handling = false;
    }
  }

  #receive(text: string): void {
    const parsed = parseLinkMessage(text);
    if (!parsed.ok) {
      // An unknown type is ignored; a known one with a bad field ends the link (9).
      if (parsed.code === "bad-message" && isUnknownType(text)) return;
      this.#send({ type: "error", code: parsed.code, message: "The message could not be read." });
      return this.close(parsed.code === "too-large" ? closeCodes.tooLarge : closeCodes.badMessage);
    }
    const { message } = parsed;
    const { state, hooks, pictures, pictureLink } = this.#options;
    switch (message.type) {
      case "pong": {
        this.#addSample(message.sentMs, message.pcMs);
        const { offset } = bestOf(this.#samples);
        if (Math.abs(offset - state.offsetMs) > protocol.clockOffsetDeadbandMs) state.clockMeasured(offset);
        return;
      }
      case "sync.manifest": {
        const theirs = manifestFromWire(message.docs);
        state.repairRevisions(theirs);
        const { send } = diffManifests(state.manifest(), theirs);
        this.#sendDocs(send);
        this.#send({ type: "sync.done", count: send.length });
        this.#doneSent = true;
        return;
      }
      case "sync.docs":
        return this.#receiveDocs(message.seq, message.docs);
      case "sync.done":
        this.peerDone = true;
        return hooks.log(`sync: the PC sent ${message.count} documents`);
      case "sync.ack":
        clearTimeout(this.#acks.get(message.seq));
        this.#acks.delete(message.seq);
        return;
      case "sync.reject":
        for (const doc of message.docs) hooks.log(`sync: the PC rejected ${doc.id} (${doc.code})`);
        return hooks.rejected(message.docs);
      case "pictures.want":
        return pictures.upload(pictureLink, message.ids);
      case "unpair":
        hooks.unpaired();
        return this.close(closeCodes.unpaired);
      case "error":
        hooks.log(`link: the PC reported ${message.code}`);
        return this.close(closeCodes.normal);
    }
  }

  #receiveDocs(seq: number, docs: readonly SyncDocEntry[]): void {
    const { state, hooks, pictures, pictureLink } = this.#options;
    const result = applyIncoming(state, docs);
    if (result.rejected.length > 0) {
      for (const doc of result.rejected) hooks.log(`sync: rejected ${doc.id} (${doc.code})`);
      this.#send({ type: "sync.reject", seq, docs: result.rejected });
    }
    this.#send({ type: "sync.ack", seq });
    if (result.applied.length > 0) hooks.log(`sync: applied ${result.applied.length} from the PC`);
    this.#sendDocs(result.corrections);
    pictures.download(pictureLink, missingPictures(state));
    const changed = [...new Set([...result.applied, ...result.corrections])];
    if (changed.length > 0) hooks.changed(changed);
  }

  #sendDocs(ids: readonly string[]): void {
    const { state, hooks } = this.#options;
    const docs: SyncDocEntry[] = ids
      .flatMap((id) => {
        const stored = parseDocumentId(id) ? state.get(id) : undefined;
        if (!stored) return [];
        const { rev, deleted, body } = stored;
        return [deleted ? { id: stored.id, rev, deleted } : { id: stored.id, rev, body: state.wireBody(stored.id, body!) }];
      })
      .sort(compareSendOrder);

    let batch: SyncDocEntry[] = [];
    let bytes = 0;
    const flush = () => {
      if (batch.length === 0) return;
      const seq = ++this.#seq;
      this.#acks.set(seq, setTimeout(() => this.close(closeCodes.timeout), protocol.ackTimeoutMs));
      this.#send({ type: "sync.docs", seq, docs: batch });
      hooks.log(`sync: sent ${batch.length} to the PC`);
      batch = [];
      bytes = 0;
    };
    for (const doc of docs) {
      const size = utf8ByteLength(JSON.stringify(doc));
      if (batch.length >= protocol.maxDocumentsPerMessage || bytes + size > protocol.batchTargetBytes) flush();
      batch.push(doc);
      bytes += size;
    }
    flush();
  }
}

function isUnknownType(text: string): boolean {
  try {
    const type = (JSON.parse(text) as { type?: unknown } | null)?.type;
    return typeof type === "string" && !(MESSAGE_TYPES as readonly string[]).includes(type);
  } catch {
    return false;
  }
}
