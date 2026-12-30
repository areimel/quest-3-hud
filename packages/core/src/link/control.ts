// What the `pair.*` and `link.*` operations drive.
import { buildPairUri, formatCode } from "@quest3hud/schema/link/pairUri";
import { limits } from "@quest3hud/schema/contract";
import type { LinkControl } from "../ops/context.ts";
import { OpError } from "../ops/errors.ts";
import type { Hub, ServerLinkStatus } from "./hub.ts";
import type { OfferBook } from "./offers.ts";

export type { ServerLinkStatus } from "./hub.ts";

export interface ControlDeps {
  offers: OfferBook;
  hub: Hub;
  deviceId: string;
  pcName(): Promise<string>;
  addresses(): string[];
  listener: {
    port(): number;
    problem(): string | null;
    /** Starts listening if it is not. */
    ensure(): Promise<void>;
    setPort(port: number): Promise<void>;
  };
}

export interface ServerLinkControl extends LinkControl {
  status(): Promise<ServerLinkStatus>;
}

export function createLinkControl(deps: ControlDeps): ServerLinkControl {
  const { offers, hub, listener } = deps;
  return {
    async startPairing() {
      await listener.ensure();
      const problem = listener.problem();
      if (problem) throw new OpError("unavailable", problem);
      const addresses = deps.addresses().slice(0, limits.maxPcAddressesInQr);
      if (addresses.length === 0) {
        throw new OpError("unavailable", "This computer has no local network address.");
      }
      const pcName = await deps.pcName();
      const offer = offers.create();
      const port = listener.port();
      return {
        uri: buildPairUri({ addresses, port, pcId: deps.deviceId, pcName, secret: offer.secret }),
        addresses,
        port,
        code: formatCode(offer.code),
        expiresAtMs: offer.expiresAtMs,
      };
    },
    pairingStatus: async () => ({ ...offers.status(), headset: await hub.headset() }),
    cancelPairing: async () => offers.cancel(),
    forget: () => hub.forget(),
    status: () => hub.status(),
    disconnect: async () => hub.disconnect(),
    async setPort(port) {
      if (!Number.isInteger(port) || port < 1 || port > 65535) {
        throw new OpError("invalid", "The port must be between 1 and 65535.");
      }
      await listener.setPort(port);
    },
  };
}
