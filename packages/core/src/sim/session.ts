// One authenticated link: the clock, the manifests, documents both ways and keep-alive (protocol 7).
import { protocol } from "@quest3hud/schema/contract";
import type { LocationRate, PeerKind, SensorGroup } from "@quest3hud/schema/contract";
import { compareSendOrder, parseDocumentId } from "@quest3hud/schema/ids";
import { encodeLinkMessage, isIgnorableMessage, parseLinkMessage, utf8ByteLength } from "@quest3hud/schema/link/messages";
import type { LinkMessage, SensorsDataMessage, SyncDocEntry } from "@quest3hud/schema/link/messages";
import { servesDocument } from "@quest3hud/schema/link/phone";
import { diffManifests, manifestFromWire, manifestToWire } from "@quest3hud/schema/link/revisions";
import type { Manifest } from "@quest3hud/schema/link/revisions";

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
  /** A phone's readings, never to be logged. */
  sensors(message: SensorsDataMessage): void;
  /** A phone's wearer pressed Align. */
  aligned(atMs: number): void;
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
  kind: PeerKind;
  /** The document kinds the server holds; absent means all (12.2). */
  docKinds: readonly string[] | undefined;
  /** The offset was measured on a PC: send it as `linkMs` and keep it (12.3). */
  linkTimeIsOurs: boolean;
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
  #subscribed = false;
  #doneSent = false;
  #handling = false;
  #ping: NodeJS.Timeout | undefined;
  #over = false;
  #resolveClosed!: (code: number) => void;

  constructor(options: SessionOptions) {
    this.#options = options;
    this.closed = new Promise((resolve) => (this.#resolveClosed = resolve));
  }

  get kind(): PeerKind {
    return this.#options.kind;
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
    const { state, linkTimeIsOurs } = this.#options;
    for (let n = 0; n < protocol.clockSamplesOnConnect; n++) await this.#sample();
    // Our own offset still counts as measured, so that the first link stamps what came before it.
    state.clockMeasured(linkTimeIsOurs ? state.offsetMs : bestOf(this.#samples).offset);
    this.#send({ type: "sync.manifest", docs: manifestToWire(this.#served(state.manifest())) });
    this.#manifestSent = true;
    this.#downloadPictures();
    this.#ping = setInterval(() => this.#sendPing(), this.#options.pingIntervalMs);
    void this.#serve();
  }

  /** Sends local changes, all in one message where they fit. Before the manifest it carries them. */
  publish(ids: readonly string[]): void {
    if (this.#manifestSent && !this.#over) this.#sendDocs(ids);
  }

  /** Replaces the subscription on this link (12.5). */
  subscribe(groups: SensorGroup[], locationRate?: LocationRate): void {
    this.#subscribed = true;
    this.#send({ type: "sensors.sub", groups, ...(locationRate ? { locationRate } : {}) });
  }

  /** Sends past every filter of the headset, for tests of a server's refusals. */
  sendRaw(message: LinkMessage): void {
    this.#send(message);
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
    const { state, linkTimeIsOurs } = this.#options;
    const sentMs = state.headsetNow();
    this.#send({ type: "ping", sentMs, ...(linkTimeIsOurs ? { linkMs: sentMs + state.offsetMs } : {}) });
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
      // An unknown type or a bad sensor message is ignored; another bad field ends the link (9, 12.5).
      if (parsed.code === "bad-message" && isIgnorable(text)) return;
      this.#send({ type: "error", code: parsed.code, message: "The message could not be read." });
      return this.close(parsed.code === "too-large" ? closeCodes.tooLarge : closeCodes.badMessage);
    }
    const { message } = parsed;
    const { state, hooks, pictures, pictureLink, kind } = this.#options;
    switch (message.type) {
      case "pong": {
        this.#addSample(message.sentMs, message.pcMs);
        const { offset } = bestOf(this.#samples);
        const moved = Math.abs(offset - state.offsetMs) > protocol.clockOffsetDeadbandMs;
        if (moved && !this.#options.linkTimeIsOurs) state.clockMeasured(offset);
        return;
      }
      case "sync.manifest": {
        const theirs = this.#served(manifestFromWire(message.docs));
        state.repairRevisions(theirs);
        const { send } = diffManifests(this.#served(state.manifest()), theirs);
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
        if (this.#serves("scan")) pictures.upload(pictureLink, message.ids);
        return;
      case "sensors.data":
        if (kind === "phone" && this.#subscribed) hooks.sensors(message);
        return;
      case "sensors.align":
        if (kind === "phone") hooks.aligned(message.atMs);
        return;
      case "unpair":
        hooks.unpaired();
        return this.close(closeCodes.unpaired);
      case "error":
        hooks.log(`link: the PC reported ${message.code}`);
        return this.close(closeCodes.normal);
    }
  }

  #receiveDocs(seq: number, docs: readonly SyncDocEntry[]): void {
    const { state, hooks, docKinds } = this.#options;
    const result = applyIncoming(state, docs, docKinds);
    if (result.rejected.length > 0) {
      for (const doc of result.rejected) hooks.log(`sync: rejected ${doc.id} (${doc.code})`);
      this.#send({ type: "sync.reject", seq, docs: result.rejected });
    }
    this.#send({ type: "sync.ack", seq });
    if (result.applied.length > 0) hooks.log(`sync: applied ${result.applied.length} from the PC`);
    this.#sendDocs(result.corrections);
    this.#downloadPictures();
    const changed = [...new Set([...result.applied, ...result.corrections])];
    if (changed.length > 0) hooks.changed(changed);
  }

  #serves(kind: "scan"): boolean {
    return this.#options.docKinds?.includes(kind) ?? true;
  }

  #served(manifest: Manifest): Manifest {
    const { docKinds } = this.#options;
    return Object.fromEntries(Object.entries(manifest).filter(([id]) => servesDocument(docKinds, id)));
  }

  #downloadPictures(): void {
    const { state, pictures, pictureLink } = this.#options;
    if (this.#serves("scan")) pictures.download(pictureLink, missingPictures(state));
  }

  #sendDocs(ids: readonly string[]): void {
    const { state, hooks } = this.#options;
    const docs: SyncDocEntry[] = ids
      .flatMap((id) => {
        const stored = parseDocumentId(id) && servesDocument(this.#options.docKinds, id) ? state.get(id) : undefined;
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

function isIgnorable(text: string): boolean {
  try {
    return isIgnorableMessage(JSON.parse(text));
  } catch {
    return false;
  }
}
