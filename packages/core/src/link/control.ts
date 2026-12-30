// What the `pair.*` and `link.*` operations drive.
import { buildPairUri, formatCode } from "@quest3hud/schema/link/pairUri";
import { limits, protocol } from "@quest3hud/schema/contract";
import type { LinkControl } from "../ops/context.ts";
import { OpError } from "../ops/errors.ts";
import type { Hub } from "./hub.ts";
import type { OfferBook } from "./offers.ts";
import { createQueue } from "./queue.ts";

/** How long after an offer's lifetime it is looked at, so that the clock has surely passed it. */
const EXPIRY_MARGIN_MS = 1000;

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
    /** Stops a listener that only an offer needed, if no offer or headset needs it now. */
    release(): Promise<void>;
    setPort(port: number): Promise<void>;
  };
}

export function createLinkControl(deps: ControlDeps): LinkControl {
  const { offers, hub, listener } = deps;
  // Starting and ending an offer take turns, so that one cannot stop the listener under the other.
  const pairing = createQueue();
  let expiry: NodeJS.Timeout | undefined;

  function watchExpiry(): void {
    clearTimeout(expiry);
    expiry = setTimeout(() => {
      if (offers.status().offer === "used") return;
      // A failure to stop only leaves the listener as it was.
      void pairing(() => listener.release()).catch(() => {});
    }, protocol.offerLifetimeMs + EXPIRY_MARGIN_MS);
    expiry.unref();
  }

  async function offer() {
    await listener.ensure();
    const problem = listener.problem();
    if (problem) throw new OpError("unavailable", problem);
    const addresses = deps.addresses().slice(0, limits.maxPcAddressesInQr);
    if (addresses.length === 0) {
      throw new OpError("unavailable", "This computer has no local network address.");
    }
    const pcName = await deps.pcName();
    const made = offers.create();
    watchExpiry();
    const port = listener.port();
    return {
      uri: buildPairUri({ addresses, port, pcId: deps.deviceId, pcName, secret: made.secret }),
      addresses,
      port,
      code: formatCode(made.code),
      expiresAtMs: made.expiresAtMs,
    };
  }

  return {
    startPairing: () =>
      pairing(async () => {
        try {
          return await offer();
        } catch (error) {
          await listener.release();
          throw error;
        }
      }),
    pairingStatus: async () => ({ ...offers.status(), headset: await hub.headset() }),
    cancelPairing: () =>
      pairing(async () => {
        // A used offer may still be on its way into the device record.
        const used = offers.status().offer === "used";
        clearTimeout(expiry);
        offers.cancel();
        if (!used) await listener.release();
      }),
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
