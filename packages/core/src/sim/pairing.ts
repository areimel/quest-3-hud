// What the headset keeps of a pairing, and where it then points its Scan server (protocol 3.4, 3.5).
import type { PeerKind } from "@quest3hud/schema/contract";
import { deriveDescriberKey } from "@quest3hud/schema/link/crypto";

import type { DescriberSettings } from "./describer.ts";
import type { HandshakeResult } from "./handshake.ts";

export interface Pairing {
  kind: PeerKind;
  pcId: string;
  pcName: string;
  /** The address that worked last is first. */
  addresses: string[];
  port: number;
  deviceSecret: Buffer;
}

export class PairingStore {
  pairing: Pairing | undefined;
  describer: DescriberSettings = { serverUrl: "", model: "default", apiKey: "", enabled: false };

  copy(): Pairing | undefined {
    const pairing = this.pairing;
    if (!pairing) return undefined;
    return { ...pairing, addresses: [...pairing.addresses], deviceSecret: Buffer.from(pairing.deviceSecret) };
  }

  /**
   * After `welcome`. A new pairing points the Scan server at the PC; a reconnect repeats that
   * only if the Scan server was still the PC. A phone never touches the Scan server (12.1).
   */
  save(address: string, port: number, result: HandshakeResult): void {
    const previous = this.pairing;
    const isNew = !previous || !previous.deviceSecret.equals(result.deviceSecret);
    const repoint = result.kind === "pc" && (isNew || this.#pointsAtPc());
    this.pairing = {
      kind: result.kind,
      pcId: result.pcId,
      pcName: result.pcName,
      addresses: [...new Set([address, ...result.addresses])],
      port: result.port,
      deviceSecret: result.deviceSecret,
    };
    if (!repoint) return;
    this.describer = {
      serverUrl: `http://${address}:${port}`,
      model: "default",
      apiKey: deriveDescriberKey(result.deviceSecret),
      enabled: true,
    };
  }

  drop(): void {
    if (this.pairing?.kind === "pc" && this.#pointsAtPc()) this.describer = { ...this.describer, apiKey: "", enabled: false };
    this.pairing = undefined;
  }

  #pointsAtPc(): boolean {
    const pairing = this.pairing;
    return !!pairing?.addresses.some((address) => this.describer.serverUrl === `http://${address}:${pairing.port}`);
  }
}
