// The headset's half of the handshake (protocol section 4). Nothing here is logged, and no
// error message carries a secret, code, nonce or proof.
import { PROTOCOL_MIN_VERSION, PROTOCOL_VERSION, protocol } from "@quest3hud/schema/contract";
import type { ErrorCode, HandshakeMode, PeerKind } from "@quest3hud/schema/contract";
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
import { encodeLinkMessage, parseLinkMessage, utf8ByteLength } from "@quest3hud/schema/link/messages";
import type { LinkMessage, WelcomeMessage } from "@quest3hud/schema/link/messages";

import type { LinkSocket } from "./transport.ts";

export type LinkProblem = ErrorCode | "pc-mismatch" | "unreachable" | "invalid-input" | "not-paired";

export class LinkError extends Error {
  readonly problem: LinkProblem;
  /** True where the headset stops and waits for the wearer (4.5). */
  readonly fatal: boolean;

  constructor(problem: LinkProblem, message: string, fatal: boolean) {
    super(message);
    this.name = "LinkError";
    this.problem = problem;
    this.fatal = fatal;
  }
}

const AGAIN = "Pair again.";

/** What the headset shows for an `error` from the PC. */
function refusal(code: ErrorCode, mode: HandshakeMode): LinkError {
  const stop: Partial<Record<ErrorCode, string>> = {
    "version-unsupported": "Update the app on the PC or the headset.",
    "pairing-closed": "Start pairing on the PC first.",
    "code-locked": "Too many tries. Show a new code on the PC.",
    "bad-proof": mode === "resume" ? AGAIN : "That code did not work.",
    "unknown-device": "The PC no longer knows this headset. Pair again.",
  };
  const message = stop[code];
  return new LinkError(code, message ?? "The link failed.", message !== undefined);
}

export interface HandshakeInput {
  mode: HandshakeMode;
  deviceId: string;
  deviceName: string;
  appVersion: string;
  /** The PC id that `challenge` must name; absent with a typed code. */
  expectedPcId?: string | undefined;
  /** The input key material of 4.3, once the salt of a typed code is known. */
  ikm: (codeSalt: Buffer | undefined) => Uint8Array;
}

export interface HandshakeResult {
  pcId: string;
  pcName: string;
  /** Which kind of server answered. */
  kind: PeerKind;
  /** The document kinds it holds; absent means all. */
  docKinds: readonly string[] | undefined;
  deviceSecret: Buffer;
  addresses: string[];
  port: number;
}

const badMessage = () => new LinkError("bad-message", "The PC sent an unexpected message.", false);

async function expect<T extends LinkMessage["type"]>(
  socket: LinkSocket,
  type: T,
  mode: HandshakeMode,
): Promise<Extract<LinkMessage, { type: T }>> {
  const received = await socket.next(protocol.handshakeStepTimeoutMs);
  if (received.kind === "timeout") throw new LinkError("timeout", "The PC did not answer.", false);
  if (received.kind === "closed") throw new LinkError("unreachable", "The PC closed the link.", false);
  if (utf8ByteLength(received.text) > protocol.maxMessageBytesBeforeAuth) throw badMessage();
  const parsed = parseLinkMessage(received.text);
  if (!parsed.ok) throw badMessage();
  if (parsed.message.type === "error") throw refusal(parsed.message.code, mode);
  if (parsed.message.type !== type) throw badMessage();
  return parsed.message as Extract<LinkMessage, { type: T }>;
}

/** Runs to `welcome` and checks the PC's proof. Closes the socket on any failure. */
export async function handshake(socket: LinkSocket, input: HandshakeInput): Promise<HandshakeResult> {
  const { mode, deviceId } = input;
  try {
    const headsetNonce = randomNonce();
    socket.send(
      encodeLinkMessage({
        type: "hello",
        protocolMin: PROTOCOL_MIN_VERSION,
        protocolMax: PROTOCOL_VERSION,
        mode,
        deviceId,
        deviceName: input.deviceName,
        appVersion: input.appVersion,
        nonce: toBase64url(headsetNonce),
      }),
    );
    const challenge = await expect(socket, "challenge", mode);
    if (input.expectedPcId !== undefined && challenge.pcId !== input.expectedPcId) {
      throw new LinkError("pc-mismatch", `This is not the expected PC. ${AGAIN}`, true);
    }
    if (challenge.protocol < PROTOCOL_MIN_VERSION || challenge.protocol > PROTOCOL_VERSION) throw badMessage();
    const pcNonce = fromBase64url(challenge.nonce, protocol.nonceBytes);
    const codeSalt =
      mode === "pair-code" ? (fromBase64url(challenge.codeSalt ?? "", protocol.codeSaltBytes) ?? undefined) : undefined;
    if (!pcNonce || (mode === "pair-code" && !codeSalt)) throw badMessage();

    const ikm = input.ikm(codeSalt);
    const transcript = buildTranscript({
      protocolMin: PROTOCOL_MIN_VERSION,
      protocolMax: PROTOCOL_VERSION,
      protocol: challenge.protocol,
      mode,
      deviceId,
      pcId: challenge.pcId,
      headsetNonce,
      pcNonce,
      codeSalt,
    });
    const proofKey = deriveProofKey(ikm, headsetNonce, pcNonce);
    socket.send(encodeLinkMessage({ type: "auth", proof: makeProof(proofKey, "headset", transcript) }));

    const welcome: WelcomeMessage = await expect(socket, "welcome", mode);
    if (!verifyProof(proofKey, "pc", transcript, welcome.proof)) {
      throw new LinkError("pc-mismatch", `The PC could not be verified. ${AGAIN}`, true);
    }
    return {
      pcId: challenge.pcId,
      pcName: challenge.pcName,
      kind: challenge.kind ?? "pc",
      docKinds: welcome.docKinds,
      // Resume keeps the secret it has (11).
      deviceSecret: mode === "resume" ? Buffer.from(ikm) : deriveDeviceSecret(ikm, headsetNonce, pcNonce),
      addresses: welcome.addresses,
      port: welcome.port,
    };
  } catch (error) {
    socket.close(protocol.closeCodes.badMessage);
    throw error;
  }
}
