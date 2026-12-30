// Scan pictures over the signed HTTP routes (protocol 2.3 and 5.8). One at a time.
import { protocol } from "@quest3hud/schema/contract";
import type { Scan } from "@quest3hud/schema/documents/scan";
import { scanDocId } from "@quest3hud/schema/ids";
import { deriveHttpKey, sha256 } from "@quest3hud/schema/link/crypto";
import { signHttpRequest } from "@quest3hud/schema/link/httpSign";

import type { HeadsetState } from "./state.ts";
import type { Transport } from "./transport.ts";

const TIMEOUT_MS = 30_000;

export interface PictureLink {
  baseUrl: string;
  deviceSecret: Buffer;
}

export class PictureQueue {
  /** Transfers waiting or running. */
  busy = 0;
  #tail: Promise<void> = Promise.resolve();
  readonly #state: HeadsetState;
  readonly #transport: Transport;
  readonly #log: (line: string) => void;

  constructor(state: HeadsetState, transport: Transport, log: (line: string) => void) {
    this.#state = state;
    this.#transport = transport;
    this.#log = log;
  }

  upload(link: PictureLink, scanIds: readonly string[]): void {
    for (const id of scanIds) this.#run("upload", id, () => this.#put(link, id));
  }

  download(link: PictureLink, scanIds: readonly string[]): void {
    for (const id of scanIds) this.#run("download", id, () => this.#get(link, id));
  }

  #run(what: string, id: string, transfer: () => Promise<string | undefined>): void {
    this.busy++;
    this.#tail = this.#tail.then(async () => {
      try {
        const outcome = await transfer();
        if (outcome) this.#log(`picture ${what} ${id}: ${outcome}`);
      } catch {
        this.#log(`picture ${what} ${id}: failed`);
      } finally {
        this.busy--;
      }
    });
  }

  async #request(link: PictureLink, method: "GET" | "PUT", scanId: string, body?: Buffer) {
    const path = protocol.picturePath.replace("{id}", scanId);
    const signed = signHttpRequest(deriveHttpKey(link.deviceSecret), {
      method,
      path,
      deviceId: this.#state.deviceId,
      timeMs: this.#state.linkNow(),
      ...(body ? { body } : {}),
    });
    return this.#transport.request(link.baseUrl + path, {
      method,
      headers: body ? { ...signed, "content-type": "image/jpeg" } : signed,
      body,
      timeoutMs: TIMEOUT_MS,
      maxBytes: protocol.maxPictureBytes,
    });
  }

  async #put(link: PictureLink, scanId: string): Promise<string | undefined> {
    const jpeg = this.#state.pictures.get(scanId);
    if (!jpeg) return undefined; // no longer held: skipped
    const { status } = await this.#request(link, "PUT", scanId, jpeg);
    return status === 204 ? "done" : `refused with status ${status}`;
  }

  async #get(link: PictureLink, scanId: string): Promise<string | undefined> {
    const scan = this.#state.body<Scan>(scanDocId(scanId));
    if (!scan?.picture || this.#state.pictures.has(scanId)) return undefined;
    const { status, body } = await this.#request(link, "GET", scanId);
    if (status !== 200) return `refused with status ${status}`;
    if (sha256(body).toString("hex") !== scan.picture.sha256) return "discarded, the hash differs";
    this.#state.pictures.set(scanId, body);
    return "done";
  }
}
