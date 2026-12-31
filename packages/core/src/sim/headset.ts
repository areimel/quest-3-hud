// A stand-in for the Quest 3: the headset's side of docs/companion/protocol.md, written apart
// from the PC's code so that the two check each other. Holds everything in memory.
import { protocol } from "@quest3hud/schema/contract";
import type { HandshakeMode, LocationRate, SensorGroup } from "@quest3hud/schema/contract";
import { deriveCodeKey } from "@quest3hud/schema/link/crypto";
import type { LinkMessage, SensorsDataMessage } from "@quest3hud/schema/link/messages";
import { isLocalHost, normaliseCode, parsePairUri } from "@quest3hud/schema/link/pairUri";

import { requestDescription, requestModels } from "./describer.ts";
import type { DescribeResult, DescriberSettings, TestResult } from "./describer.ts";
import { LinkError, handshake } from "./handshake.ts";
import type { HandshakeInput } from "./handshake.ts";
import { PairingStore } from "./pairing.ts";
import type { Pairing } from "./pairing.ts";
import { PictureQueue } from "./pictures.ts";
import type { Rejection } from "./receive.ts";
import { LinkSession } from "./session.ts";
import { HeadsetState } from "./state.ts";
import type { StateOptions, Stored } from "./state.ts";
import { networkTransport } from "./transport.ts";
import type { LinkSocket, Transport } from "./transport.ts";
import { WearerEdits } from "./wearer.ts";

export interface HeadsetOptions extends StateOptions {
  transport?: Transport | undefined;
  /** Reconnect by itself after a lost link (7.6). */
  autoReconnect?: boolean | undefined;
  pingIntervalMs?: number | undefined;
  reconnectDelaysMs?: readonly number[] | undefined;
}

export type LinkStatus = "disconnected" | "connecting" | "connected" | "stopped";

const { closeCodes } = protocol;
/** Close codes after which the headset does not try again (4.5). */
const FINAL_CLOSES: readonly number[] = [
  closeCodes.replaced, closeCodes.unpaired, closeCodes.authFailed, closeCodes.versionUnsupported,
];

export class SimulatedHeadset extends WearerEdits {
  status: LinkStatus = "disconnected";
  /** What the headset would show after a failure. */
  problem: string | undefined;
  /** Documents of ours that the PC rejected. */
  readonly rejections: Rejection[] = [];
  /** A phone's readings on the present or last link. */
  readonly sensors: SensorsDataMessage[] = [];
  /** The `atMs` of each Align press on the present or last link. */
  readonly aligns: number[] = [];

  protected readonly state: HeadsetState;
  readonly #transport: Transport;
  readonly #options: HeadsetOptions;
  readonly #pictures: PictureQueue;
  readonly #changeListeners = new Set<(ids: string[]) => void>();
  readonly #logListeners = new Set<(line: string) => void>();
  readonly #sensorListeners = new Set<(message: SensorsDataMessage) => void>();
  readonly #paired = new PairingStore();
  #session: LinkSession | undefined;
  #retry: NodeJS.Timeout | undefined;
  #attempt = 0;

  constructor(options: HeadsetOptions = {}) {
    super();
    this.#options = options;
    this.state = new HeadsetState(options);
    this.#transport = options.transport ?? networkTransport;
    this.#pictures = new PictureQueue(this.state, this.#transport, (line) => this.#log(line));
  }

  get deviceId(): string {
    return this.state.deviceId;
  }

  get offsetMs(): number {
    return this.state.offsetMs;
  }

  linkNow(): number {
    return this.state.linkNow();
  }

  /** The stored pairing, the secret included: for tests, never for a log. */
  pairing(): Pairing | undefined {
    return this.#paired.copy();
  }

  describerSettings(): DescriberSettings {
    return { ...this.#paired.describer };
  }

  /** Every document and tombstone. The timer is in the headset's own time. */
  documents(): Stored[] {
    return this.state.entries();
  }

  /** One document; a shipped profile that was never edited is found too. */
  get(id: string): Stored | undefined {
    return structuredClone(this.state.get(id));
  }

  picture(scanId: string): Buffer | undefined {
    return this.state.pictures.get(scanId);
  }

  onChange(listener: (ids: string[]) => void): () => void {
    this.#changeListeners.add(listener);
    return () => this.#changeListeners.delete(listener);
  }

  /** Lines holding ids, counts and states only. */
  onLog(listener: (line: string) => void): () => void {
    this.#logListeners.add(listener);
    return () => this.#logListeners.delete(listener);
  }

  onSensors(listener: (message: SensorsDataMessage) => void): () => void {
    this.#sensorListeners.add(listener);
    return () => this.#sensorListeners.delete(listener);
  }

  /** Asks the phone for sensor groups. Not kept across connections. */
  subscribeSensors(groups: SensorGroup[], locationRate?: LocationRate): void {
    if (this.#session?.kind !== "phone") throw new LinkError("not-paired", "There is no link to a phone.", false);
    this.#session.subscribe(groups, locationRate);
  }

  /** Sends a message past all of the headset's own filters, for tests of a server's refusals. */
  sendRaw(message: LinkMessage): void {
    if (!this.#session) throw new LinkError("not-paired", "There is no link.", false);
    this.#session.sendRaw(message);
  }

  // Pairing and the link.

  async pairWithUri(uri: string): Promise<void> {
    const parsed = parsePairUri(uri);
    if (!parsed.ok) throw new LinkError("invalid-input", `The pairing link is ${parsed.reason}.`, true);
    const { addresses, port, pcId, secret } = parsed.value;
    await this.#link(addresses, port, "pair-qr", { expectedPcId: pcId, ikm: () => secret });
  }

  async pairWithCode(address: string, port: number, typed: string): Promise<void> {
    const code = normaliseCode(typed);
    if (code === null || !isLocalHost(address)) {
      throw new LinkError("invalid-input", "That address or code cannot be used.", true);
    }
    await this.#link([address], port, "pair-code", { ikm: (salt) => deriveCodeKey(code, salt!) });
  }

  /** Resumes with the stored device secret. */
  async connect(): Promise<void> {
    const pairing = this.#paired.pairing;
    if (!pairing) throw new LinkError("not-paired", "This headset is not paired.", true);
    const secret = pairing.deviceSecret;
    await this.#link(pairing.addresses, pairing.port, "resume", { expectedPcId: pairing.pcId, ikm: () => secret });
  }

  async disconnect(): Promise<void> {
    clearTimeout(this.#retry);
    const session = this.#session;
    this.#session = undefined;
    session?.close(closeCodes.normal);
    await session?.closed;
    if (this.status !== "stopped") this.status = "disconnected";
  }

  /** Forget PC (3.5): documents and revisions stay. */
  async forget(): Promise<void> {
    this.#session?.unpair();
    await this.disconnect();
    this.#dropPairing();
    this.status = "disconnected";
  }

  async #link(
    addresses: readonly string[],
    port: number,
    mode: HandshakeMode,
    input: Pick<HandshakeInput, "ikm" | "expectedPcId">,
  ): Promise<void> {
    await this.disconnect();
    this.status = "connecting";
    this.problem = undefined;
    try {
      const { socket, address } = await this.#open(addresses, port);
      const result = await handshake(socket, {
        ...input, mode, deviceId: this.state.deviceId, deviceName: "Simulated headset", appVersion: "0.0.0-sim",
      });
      this.#paired.save(address, port, result);
      this.sensors.length = 0;
      this.aligns.length = 0;
      const session = new LinkSession({
        state: this.state,
        socket,
        pictures: this.#pictures,
        pictureLink: { baseUrl: `http://${address}:${port}`, deviceSecret: result.deviceSecret },
        pingIntervalMs: this.#options.pingIntervalMs ?? protocol.pingIntervalMs,
        kind: result.kind,
        docKinds: result.docKinds,
        linkTimeIsOurs: result.kind === "phone" && this.#options.pcOffsetMs !== undefined,
        hooks: {
          log: (line) => this.#log(line),
          changed: (ids) => this.#emit(ids),
          unpaired: () => this.#dropPairing(),
          rejected: (docs) => this.rejections.push(...docs),
          sensors: (message) => {
            this.sensors.push(message);
            for (const listener of this.#sensorListeners) listener(message);
          },
          aligned: (atMs) => this.aligns.push(atMs),
        },
      });
      this.#session = session;
      await session.start();
      this.status = "connected";
      this.#attempt = 0;
      this.#log(`link: connected (${mode})`);
      void session.closed.then((code) => this.#lost(session, code));
    } catch (error) {
      this.#session?.close(closeCodes.normal);
      this.#session = undefined;
      const fatal = error instanceof LinkError && error.fatal;
      this.status = fatal ? "stopped" : "disconnected";
      this.problem = error instanceof Error ? error.message : "The link failed.";
      this.#log(`link: ${this.problem}`);
      throw error;
    }
  }

  async #open(addresses: readonly string[], port: number): Promise<{ socket: LinkSocket; address: string }> {
    for (const address of addresses) {
      try {
        const url = `ws://${address}:${port}${protocol.linkPath}`;
        return { socket: await this.#transport.connect(url, protocol.connectTimeoutMs), address };
      } catch {
        // the next address
      }
    }
    throw new LinkError("unreachable", "The PC could not be reached.", false);
  }

  #dropPairing(): void {
    this.#paired.drop();
    this.#log("link: the pairing was removed");
  }

  #lost(session: LinkSession, code: number): void {
    if (this.#session !== session) return; // we closed it ourselves
    this.#session = undefined;
    const final = FINAL_CLOSES.includes(code);
    this.status = final ? "stopped" : "disconnected";
    this.#log(`link: closed (${code})`);
    if (!final && this.#options.autoReconnect) this.#reconnectLater();
  }

  #reconnectLater(): void {
    const delays = this.#options.reconnectDelaysMs ?? protocol.reconnectDelaysMs;
    const delay = delays[Math.min(this.#attempt++, delays.length - 1)]!;
    this.#retry = setTimeout(() => {
      this.connect().catch(() => {
        if (this.status !== "stopped") this.#reconnectLater();
      });
    }, delay);
  }

  /** Resolves once everything is sent and acknowledged and the PC's `sync.done` has arrived. */
  async waitForIdle(timeoutMs = 5000): Promise<void> {
    const deadline = Date.now() + timeoutMs;
    do {
      await new Promise((resolve) => setTimeout(resolve, 10));
      if (this.#session?.idle) return;
    } while (this.#session && Date.now() < deadline);
    throw new Error(this.#session ? "The simulated headset did not become idle." : "The simulated headset is not connected.");
  }

  // The Scan server.

  describe(jpeg: Uint8Array, hintLabel?: string): Promise<DescribeResult> {
    return requestDescription(this.#transport, this.#usableDescriber(), jpeg, hintLabel);
  }

  testServer(): Promise<TestResult> {
    return requestModels(this.#transport, this.#usableDescriber());
  }

  #usableDescriber(): DescriberSettings {
    const { describer } = this.#paired;
    if (!describer.enabled) throw new LinkError("not-paired", "No Scan server is set up.", true);
    return describer;
  }

  protected publish(ids: string[]): boolean {
    if (ids.length === 0) return false;
    this.#session?.publish(ids);
    this.#emit(ids);
    return true;
  }

  #emit(ids: string[]): void {
    for (const listener of this.#changeListeners) listener(ids);
  }

  #log(line: string): void {
    for (const listener of this.#logListeners) listener(line);
  }
}
