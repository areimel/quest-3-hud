// The PC's half of the handshake (protocol 4): hello -> challenge, auth -> welcome. One per
// connection, knows nothing of sockets. Nothing here is logged, and no message says which part
// of a proof was wrong.
import { PROTOCOL_MIN_VERSION, PROTOCOL_VERSION, protocol } from "@quest3hud/schema/contract";
import type { ErrorCode, HandshakeMode } from "@quest3hud/schema/contract";
import {
  buildTranscript,
  deriveDeviceSecret,
  deriveProofKey,
  fromBase64url,
  makeProof,
  randomNonce,
  toBase64url,
  verifyProof,
} from "@quest3hud/schema/link/crypto";
import {
  ERROR_CLOSE_CODES,
  parseLinkMessage,
  utf8ByteLength,
} from "@quest3hud/schema/link/messages";
import type {
  ErrorMessage,
  HelloMessage,
  LinkMessage,
  WelcomeMessage,
} from "@quest3hud/schema/link/messages";
import type { Offer, OfferBook } from "./offers.ts";

/** Protocol 4.1. */
export const WRONG_PROOF_DELAY_MS = 1000;

export interface HandshakeDeps {
  pcId: string;
  pcName(): Promise<string>;
  appVersion: string;
  offers: OfferBook;
  /** Null for a headset the PC does not know. */
  deviceSecret(deviceId: string): Promise<Uint8Array | null>;
  welcomeAddress(): { addresses: string[]; port: number };
  /** For the test vectors. */
  nonce?: () => Uint8Array;
}

export interface Peer {
  mode: HandshakeMode;
  deviceId: string;
  deviceName: string;
  deviceSecret: Uint8Array;
}

export type HandshakeStep =
  | { kind: "continue"; send: LinkMessage }
  /** Save the peer before sending `welcome` (3.4). */
  | { kind: "accept"; send: WelcomeMessage; peer: Peer }
  | { kind: "reject"; send: ErrorMessage; closeCode: number; delayMs: number };

const messages: Record<ErrorCode, string> = {
  "bad-message": "The message was not expected.",
  "version-unsupported": "Update the app on the PC or the headset.",
  "pairing-closed": "Start pairing on the PC first.",
  "code-locked": "Too many tries. Show a new code on the PC.",
  "bad-proof": "The proof was wrong.",
  "unknown-device": "The PC does not know this headset.",
  timeout: "The headset did not answer in time.",
  "too-large": "The message is too large.",
  internal: "Something went wrong on the PC.",
};

/** The `error` message of a code and the close code that follows it (4.5). */
export function linkError(code: ErrorCode, extra: Partial<ErrorMessage> = {}) {
  const send: ErrorMessage = { type: "error", code, message: messages[code], ...extra };
  return { send, closeCode: ERROR_CLOSE_CODES[code] };
}

interface Challenged {
  hello: HelloMessage;
  version: number;
  pcNonce: Uint8Array;
  ikm: Uint8Array;
  /** Set in the pairing modes. */
  offer: Offer | null;
}

export interface Handshake {
  receiveText(text: string): Promise<HandshakeStep>;
  receive(message: LinkMessage): Promise<HandshakeStep>;
  /** How long to wait for the next message. */
  readonly timeoutMs: number;
  timedOut(): HandshakeStep;
}

function reject(code: ErrorCode, extra?: Partial<ErrorMessage>, delayMs = 0): HandshakeStep {
  return { kind: "reject", ...linkError(code, extra), delayMs };
}

export function createHandshake(deps: HandshakeDeps): Handshake {
  let challenged: Challenged | null = null;
  let finished = false;

  async function onHello(hello: HelloMessage): Promise<HandshakeStep> {
    const { protocolMin, protocolMax, mode, deviceId } = hello;
    if (protocolMin > protocolMax) return reject("bad-message");
    const version = Math.min(protocolMax, PROTOCOL_VERSION);
    if (version < Math.max(protocolMin, PROTOCOL_MIN_VERSION)) {
      return reject("version-unsupported", {
        protocolMin: PROTOCOL_MIN_VERSION,
        protocolMax: PROTOCOL_VERSION,
      });
    }

    let ikm: Uint8Array;
    let offer: Offer | null = null;
    if (mode === "resume") {
      const secret = await deps.deviceSecret(deviceId);
      if (!secret) return reject("unknown-device");
      ikm = secret;
    } else {
      offer = deps.offers.current();
      if (!offer) return reject("pairing-closed");
      if (mode === "pair-code" && deps.offers.codeLocked()) return reject("code-locked");
      ikm = mode === "pair-code" ? offer.codeKey : offer.secret;
    }

    const pcName = await deps.pcName();
    const pcNonce = (deps.nonce ?? randomNonce)();
    challenged = { hello, version, pcNonce, ikm, offer };
    return {
      kind: "continue",
      send: {
        type: "challenge",
        protocol: version,
        pcId: deps.pcId,
        pcName,
        nonce: toBase64url(pcNonce),
        ...(mode === "pair-code" && offer ? { codeSalt: toBase64url(offer.codeSalt) } : {}),
      },
    };
  }

  async function onAuth(state: Challenged, proof: string): Promise<HandshakeStep> {
    const { hello, version, pcNonce, ikm, offer } = state;
    const { mode, deviceId } = hello;
    // Read again: the headset may have been forgotten since `hello`.
    const stored = mode === "resume" ? await deps.deviceSecret(deviceId) : null;
    if (mode === "resume" && !(stored && Buffer.from(stored).equals(ikm))) {
      return reject("unknown-device");
    }
    // From here to `use()` nothing waits, so parallel connections cannot get extra tries or
    // pair twice with one offer.
    if (offer) {
      if (deps.offers.current() !== offer) return reject("pairing-closed");
      if (mode === "pair-code" && deps.offers.codeLocked()) return reject("code-locked");
    }

    const headsetNonce = fromBase64url(hello.nonce, protocol.nonceBytes);
    if (!headsetNonce) return reject("bad-message");
    const transcript = buildTranscript({
      protocolMin: hello.protocolMin,
      protocolMax: hello.protocolMax,
      protocol: version,
      mode,
      deviceId,
      pcId: deps.pcId,
      headsetNonce,
      pcNonce,
      codeSalt: offer?.codeSalt,
    });
    const proofKey = deriveProofKey(ikm, headsetNonce, pcNonce);
    if (!verifyProof(proofKey, "headset", transcript, proof)) {
      const extra = mode === "pair-code" ? { attemptsLeft: deps.offers.wrongCode() } : {};
      return reject("bad-proof", extra, WRONG_PROOF_DELAY_MS);
    }
    if (offer) deps.offers.use();

    return {
      kind: "accept",
      send: {
        type: "welcome",
        proof: makeProof(proofKey, "pc", transcript),
        ...deps.welcomeAddress(),
        appVersion: deps.appVersion,
      },
      peer: {
        mode,
        deviceId,
        deviceName: hello.deviceName,
        deviceSecret: offer ? deriveDeviceSecret(ikm, headsetNonce, pcNonce) : ikm,
      },
    };
  }

  async function receive(message: LinkMessage): Promise<HandshakeStep> {
    if (finished) return reject("bad-message");
    let step: HandshakeStep;
    if (!challenged && message.type === "hello") step = await onHello(message);
    else if (challenged && message.type === "auth") step = await onAuth(challenged, message.proof);
    else step = reject("bad-message");
    finished = step.kind !== "continue";
    return step;
  }

  return {
    receive,
    async receiveText(text) {
      const parsed =
        utf8ByteLength(text) > protocol.maxMessageBytesBeforeAuth
          ? ({ ok: false, code: "too-large" } as const)
          : parseLinkMessage(text);
      if (parsed.ok) return receive(parsed.message);
      finished = true;
      return reject(parsed.code);
    },
    get timeoutMs() {
      return challenged ? protocol.authTimeoutMs : protocol.handshakeStepTimeoutMs;
    },
    timedOut() {
      finished = true;
      return reject("timeout");
    },
  };
}
