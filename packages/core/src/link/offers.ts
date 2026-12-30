// The pairing offer (protocol 3.1): at most one, held in memory only. Its secret and code
// never go into a log or an error.
import { protocol } from "@quest3hud/schema/contract";
import {
  deriveCodeKey,
  randomCode,
  randomCodeSalt,
  randomPairingSecret,
} from "@quest3hud/schema/link/crypto";
import type { PairStatus } from "../ops/context.ts";

export interface Offer {
  secret: Uint8Array;
  /** Normalised, without the hyphen. */
  code: string;
  codeSalt: Uint8Array;
  /** Derived from the code once, when the offer is made (4.3). */
  codeKey: Uint8Array;
  expiresAtMs: number;
}

export interface OfferRandom {
  secret(): Uint8Array;
  code(): string;
  codeSalt(): Uint8Array;
}

export interface OfferBook {
  /** A new offer, replacing any earlier one. */
  create(): Offer;
  /** The offer that can still be used: not expired, used or cancelled. */
  current(): Offer | null;
  codeLocked(): boolean;
  /** Counts one wrong typed code and returns how many tries are left. */
  wrongCode(): number;
  /** Ends the offer by a successful pairing. */
  use(): void;
  cancel(): void;
  status(): Pick<PairStatus, "offer" | "expiresAtMs">;
}

const realRandom: OfferRandom = {
  secret: randomPairingSecret,
  code: randomCode,
  codeSalt: randomCodeSalt,
};

export function createOfferBook(now: () => number, random: OfferRandom = realRandom): OfferBook {
  let offer: Offer | null = null;
  let used = false;
  let attemptsLeft = 0;

  const current = (): Offer | null =>
    offer && !used && now() < offer.expiresAtMs ? offer : null;

  return {
    current,
    create() {
      const code = random.code();
      const codeSalt = random.codeSalt();
      offer = {
        secret: random.secret(),
        code,
        codeSalt,
        codeKey: deriveCodeKey(code, codeSalt),
        expiresAtMs: now() + protocol.offerLifetimeMs,
      };
      used = false;
      attemptsLeft = protocol.codeMaxAttempts;
      return offer;
    },
    codeLocked: () => attemptsLeft <= 0,
    wrongCode: () => (attemptsLeft = Math.max(0, attemptsLeft - 1)),
    use: () => void (used = true),
    cancel: () => void (offer = null),
    status() {
      if (!offer) return { offer: "none", expiresAtMs: null };
      const { expiresAtMs } = offer;
      if (used) return { offer: "used", expiresAtMs };
      if (!current()) return { offer: "expired", expiresAtMs };
      return { offer: attemptsLeft <= 0 ? "locked" : "open", expiresAtMs };
    },
  };
}
