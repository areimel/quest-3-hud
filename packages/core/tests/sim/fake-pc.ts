// A minimal scripted PC for the simulator's tests: the PC half of the protocol, built on the
// schema package only. It records what arrives and sends what a test asks it to.
import { createServer } from "node:http";
import type { IncomingMessage, ServerResponse } from "node:http";
import { WebSocketServer } from "ws";
import type { WebSocket } from "ws";

import { PHONE_DOCUMENT_KINDS } from "@quest3hud/schema/contract";
import {
  buildTranscript, deriveCodeKey, deriveDescriberKey, deriveDeviceSecret, deriveHttpKey, deriveProofKey,
  fromBase64url, makeProof, randomCode, randomCodeSalt, randomNonce, randomPairingSecret, sha256, toBase64url,
  verifyProof,
} from "@quest3hud/schema/link/crypto";
import { NonceMemory, verifyHttpRequest } from "@quest3hud/schema/link/httpSign";
import { encodeLinkMessage, parseLinkMessage } from "@quest3hud/schema/link/messages";
import type { HelloMessage, LinkMessage, SyncDocEntry } from "@quest3hud/schema/link/messages";
import { buildPairUri } from "@quest3hud/schema/link/pairUri";
import { compareRevisions } from "@quest3hud/schema/link/revisions";
import type { Revision } from "@quest3hud/schema/link/revisions";

export const PC_ID = "pc_ffeeddccbbaa9988";
export const PHONE_ID = "ph_8899aabbccddeeff";

type Of<T extends LinkMessage["type"]> = Extract<LinkMessage, { type: T }>;

export class FakePc {
  readonly secret = randomPairingSecret();
  readonly code = randomCode();
  readonly codeSalt = randomCodeSalt();
  /** The PC's documents, sent when the headset's manifest shows it lacks them. */
  readonly docs = new Map<string, SyncDocEntry>();
  readonly pictures = new Map<string, Buffer>();
  readonly received: LinkMessage[] = [];
  readonly describeRequests: string[] = [];
  /** Everything secret that crossed the handshake, to look for in logs. */
  readonly secrets: string[] = [];
  connections = 0;
  deviceSecret: Buffer | undefined;
  deviceId = "";
  port = 0;
  #socket: WebSocket | undefined;
  readonly #nonces = new NonceMemory();
  readonly #phone: boolean;
  readonly #id: string;
  readonly #docKinds: string[] | undefined;
  readonly #http = createServer((request, response) => void this.#serve(request, response));
  readonly #ws = new WebSocketServer({ server: this.#http, path: "/link" });

  /** A PC by default; a phone serves `PHONE_DOCUMENT_KINDS` and no HTTP. */
  constructor(options: { kind?: "phone"; docKinds?: string[] } = {}) {
    this.#phone = options.kind === "phone";
    this.#id = this.#phone ? PHONE_ID : PC_ID;
    this.#docKinds = options.docKinds ?? (this.#phone ? [...PHONE_DOCUMENT_KINDS] : undefined);
  }

  async start(): Promise<this> {
    this.#ws.on("connection", (socket) => this.#accept(socket));
    await new Promise<void>((resolve) => this.#http.listen(0, "127.0.0.1", resolve));
    this.port = (this.#http.address() as { port: number }).port;
    return this;
  }

  async stop(): Promise<void> {
    this.drop();
    this.#ws.close();
    this.#http.closeAllConnections();
    await new Promise((resolve) => this.#http.close(resolve));
  }

  uri(secret: Uint8Array = this.secret): string {
    return buildPairUri({
      addresses: ["127.0.0.1"], port: this.port, pcId: this.#id, pcName: "Test PC", secret,
      ...(this.#phone ? { kind: "phone" as const } : {}),
    });
  }

  drop(): void {
    for (const socket of this.#ws.clients) socket.terminate();
  }

  send(message: LinkMessage): void {
    this.#socket!.send(encodeLinkMessage(message));
  }

  /** Text as it is, for messages the schema would refuse. */
  sendText(text: string): void {
    this.#socket!.send(text);
  }

  /** The last `sensors.sub` of the headset, on any connection. */
  get subscription(): Of<"sensors.sub"> | undefined {
    return this.of("sensors.sub").at(-1);
  }

  of<T extends LinkMessage["type"]>(type: T): Of<T>[] {
    return this.received.filter((m): m is Of<T> => m.type === type);
  }

  /** The documents the headset has sent, in order. */
  sentDocs(): SyncDocEntry[] {
    return this.of("sync.docs").flatMap((m) => m.docs);
  }

  async until(check: () => boolean, timeoutMs = 3000): Promise<void> {
    const deadline = Date.now() + timeoutMs;
    while (!check()) {
      if (Date.now() > deadline) throw new Error("The expected traffic did not arrive.");
      await new Promise((resolve) => setTimeout(resolve, 5));
    }
  }

  #pushes = 0;

  /** Sends documents and waits for the headset's acknowledgement of that message. */
  async push(...docs: SyncDocEntry[]): Promise<number> {
    const seq = 1000 + ++this.#pushes;
    this.send({ type: "sync.docs", seq, docs });
    await this.until(() => this.of("sync.ack").some((ack) => ack.seq === seq));
    return seq;
  }

  #accept(socket: WebSocket): void {
    this.connections++;
    this.#socket = socket;
    const nonce = randomNonce();
    let hello: HelloMessage | undefined;
    let authed = false;
    socket.on("message", (data) => {
      const parsed = parseLinkMessage(data.toString());
      if (!parsed.ok) return;
      const { message } = parsed;
      if (authed) return this.#receive(message);
      if (message.type === "hello") {
        hello = message;
        this.deviceId = message.deviceId;
        this.secrets.push(message.nonce, toBase64url(nonce));
        if (message.mode === "resume" && !this.deviceSecret) return this.#refuse(socket, "unknown-device");
        const codeSalt = message.mode === "pair-code" ? { codeSalt: toBase64url(this.codeSalt) } : {};
        socket.send(encodeLinkMessage({
          type: "challenge", protocol: 1, pcId: this.#id, pcName: "Test PC", nonce: toBase64url(nonce), ...codeSalt,
          ...(this.#phone ? { kind: "phone" as const } : {}),
        }));
      } else if (message.type === "auth" && hello) {
        const headsetNonce = fromBase64url(hello.nonce, 32)!;
        const ikm =
          hello.mode === "pair-qr" ? this.secret
          : hello.mode === "pair-code" ? deriveCodeKey(this.code, this.codeSalt)
          : this.deviceSecret!;
        const transcript = buildTranscript({
          protocolMin: hello.protocolMin, protocolMax: hello.protocolMax, protocol: 1, mode: hello.mode,
          deviceId: hello.deviceId, pcId: this.#id, headsetNonce, pcNonce: nonce, codeSalt: this.codeSalt,
        });
        const key = deriveProofKey(ikm, headsetNonce, nonce);
        this.secrets.push(message.proof);
        if (!verifyProof(key, "headset", transcript, message.proof)) return this.#refuse(socket, "bad-proof");
        if (hello.mode !== "resume") this.deviceSecret = deriveDeviceSecret(ikm, headsetNonce, nonce);
        authed = true;
        const proof = makeProof(key, "pc", transcript);
        this.secrets.push(proof);
        socket.send(encodeLinkMessage({
          type: "welcome", proof, addresses: ["127.0.0.1"], port: this.port, appVersion: "test",
          ...(this.#docKinds ? { docKinds: this.#docKinds } : {}),
        }));
      }
    });
  }

  #refuse(socket: WebSocket, code: "unknown-device" | "bad-proof"): void {
    socket.send(encodeLinkMessage({ type: "error", code, message: "Refused." }));
    socket.close(4401);
  }

  #receive(message: LinkMessage): void {
    this.received.push(message);
    if (message.type === "ping") this.send({ type: "pong", sentMs: message.sentMs, pcMs: Date.now() });
    if (message.type === "sync.manifest") {
      const mine = Object.fromEntries([...this.docs.values()].map((d) => [d.id, d.rev]));
      this.send({ type: "sync.manifest", docs: mine });
      const newer = (rev: Revision, theirs?: Revision) => !theirs || compareRevisions(rev, theirs) > 0;
      const docs = [...this.docs.values()].filter((d) => newer(d.rev, message.docs[d.id]));
      if (docs.length > 0) this.send({ type: "sync.docs", seq: 1, docs });
      this.send({ type: "sync.done", count: docs.length });
    }
    if (message.type === "sync.docs") this.send({ type: "sync.ack", seq: message.seq });
  }

  async #serve(request: IncomingMessage, response: ServerResponse): Promise<void> {
    const chunks: Buffer[] = [];
    for await (const chunk of request) chunks.push(chunk as Buffer);
    const body = Buffer.concat(chunks);
    const path = request.url ?? "";
    const reply = (status: number, content?: string | Buffer) => response.writeHead(status).end(content);
    if (this.#phone) return void reply(404);
    if (path.startsWith("/v1/scans/")) {
      const check = verifyHttpRequest({
        method: request.method!, path, headers: request.headers, body, nowMs: Date.now(), nonces: this.#nonces,
        httpKeyFor: (id) =>
          id === this.deviceId && this.deviceSecret ? deriveHttpKey(this.deviceSecret) : undefined,
      });
      if (!check.ok) return void reply(401);
      const id = path.split("/")[3]!;
      if (request.method === "PUT") {
        this.pictures.set(id, body);
        return void reply(204);
      }
      const picture = this.pictures.get(id);
      return void (picture ? reply(200, picture) : reply(404));
    }
    const key = this.deviceSecret && `Bearer ${deriveDescriberKey(this.deviceSecret)}`;
    if (request.headers.authorization !== key) return void reply(401);
    if (path === "/v1/models") return void reply(200, JSON.stringify({ object: "list", data: [{ id: "default" }] }));
    this.describeRequests.push(body.toString("utf8"));
    const content = JSON.stringify({ name: "Scissors", category: "Hand tool", summary: "Sharp.", details: ["Steel"] });
    reply(200, JSON.stringify({ choices: [{ message: { role: "assistant", content }, finish_reason: "stop" }] }));
  }
}

export const pictureInfo = (jpeg: Buffer) => ({ sha256: sha256(jpeg).toString("hex"), bytes: jpeg.length });
