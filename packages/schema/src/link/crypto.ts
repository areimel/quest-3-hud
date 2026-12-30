// Node-only. Byte construction, proofs and keys of docs/companion/protocol.md sections 3 and 4.
// Nothing here may put a secret, code, key, proof or nonce into a log or an error message.
import { createHash, createHmac, pbkdf2Sync, randomBytes, randomInt, timingSafeEqual } from "node:crypto";

import contract from "../../hud-contract.json" with { type: "json" };

const { protocol } = contract;

export type HandshakeMode = "pair-qr" | "pair-code" | "resume";
export type ProofRole = "headset" | "pc";

export interface TranscriptInput {
  protocolMin: number;
  protocolMax: number;
  protocol: number;
  mode: HandshakeMode;
  deviceId: string;
  pcId: string;
  headsetNonce: Uint8Array;
  pcNonce: Uint8Array;
  /** Signed only in pair-code; ignored in the other modes. */
  codeSalt?: Uint8Array | undefined;
}

export function hmacSha256(key: Uint8Array, data: Uint8Array): Buffer {
  return createHmac("sha256", key).update(data).digest();
}

export function sha256(data: Uint8Array): Buffer {
  return createHash("sha256").update(data).digest();
}

/** HKDF-SHA256 (RFC 5869) with a 32-byte output, written as the two HMACs the C# side uses. */
export function deriveKey(ikm: Uint8Array, salt: Uint8Array, info: string): Buffer {
  const prk = hmacSha256(salt, ikm);
  return hmacSha256(prk, Buffer.concat([Buffer.from(info, "ascii"), Buffer.of(1)]));
}

/** Each part as uint16 big-endian byte length, then the bytes. Numbers are written as decimal text. */
export function lengthPrefixed(...parts: (string | number | Uint8Array)[]): Buffer {
  const chunks = parts.flatMap((part) => {
    const bytes = part instanceof Uint8Array ? part : Buffer.from(String(part), "utf8");
    const length = Buffer.alloc(2);
    length.writeUInt16BE(bytes.length); // throws above 65535
    return [length, bytes];
  });
  return Buffer.concat(chunks);
}

export function toBase64url(bytes: Uint8Array): string {
  return Buffer.from(bytes).toString("base64url");
}

/** Null unless the text is unpadded base64url of exactly `byteLength` bytes. */
export function fromBase64url(text: string, byteLength: number): Buffer | null {
  if (text.length !== Math.ceil((byteLength * 4) / 3) || !/^[A-Za-z0-9_-]*$/.test(text)) return null;
  return Buffer.from(text, "base64url");
}

/** Constant time for equal lengths; the length of a MAC is public. */
export function constantTimeEqual(a: Uint8Array, b: Uint8Array): boolean {
  return a.length === b.length && timingSafeEqual(a, b);
}

function requireLength(bytes: Uint8Array, expected: number, what: string): Uint8Array {
  if (bytes.length !== expected) throw new RangeError(`${what} must be ${expected} bytes`);
  return bytes;
}

/** The ikm of mode pair-code. The code must already be normalised (normaliseCode in pairUri.ts). */
export function deriveCodeKey(code: string, codeSalt: Uint8Array): Buffer {
  requireLength(codeSalt, protocol.codeSaltBytes, "codeSalt");
  return pbkdf2Sync(Buffer.from(code, "ascii"), codeSalt, protocol.codePbkdf2Iterations, 32, "sha256");
}

export function buildTranscript(input: TranscriptInput): Buffer {
  const codeSalt =
    input.mode === "pair-code"
      ? requireLength(input.codeSalt ?? new Uint8Array(), protocol.codeSaltBytes, "codeSalt")
      : new Uint8Array();
  return lengthPrefixed(
    "q3hud-link/1",
    input.protocolMin,
    input.protocolMax,
    input.protocol,
    input.mode,
    input.deviceId,
    input.pcId,
    requireLength(input.headsetNonce, protocol.nonceBytes, "headsetNonce"),
    requireLength(input.pcNonce, protocol.nonceBytes, "pcNonce"),
    codeSalt,
  );
}

function nonceSalt(headsetNonce: Uint8Array, pcNonce: Uint8Array): Buffer {
  return Buffer.concat([
    requireLength(headsetNonce, protocol.nonceBytes, "headsetNonce"),
    requireLength(pcNonce, protocol.nonceBytes, "pcNonce"),
  ]);
}

export function deriveProofKey(ikm: Uint8Array, headsetNonce: Uint8Array, pcNonce: Uint8Array): Buffer {
  return deriveKey(ikm, nonceSalt(headsetNonce, pcNonce), "q3hud/1 proof");
}

/** Pairing modes only; resume keeps the secret it has. */
export function deriveDeviceSecret(ikm: Uint8Array, headsetNonce: Uint8Array, pcNonce: Uint8Array): Buffer {
  return deriveKey(ikm, nonceSalt(headsetNonce, pcNonce), "q3hud/1 device-secret");
}

function proofBytes(proofKey: Uint8Array, role: ProofRole, transcript: Uint8Array): Buffer {
  return hmacSha256(proofKey, Buffer.concat([lengthPrefixed(role), transcript]));
}

export function makeProof(proofKey: Uint8Array, role: ProofRole, transcript: Uint8Array): string {
  return toBase64url(proofBytes(proofKey, role, transcript));
}

export function verifyProof(
  proofKey: Uint8Array,
  role: ProofRole,
  transcript: Uint8Array,
  presented: string,
): boolean {
  const bytes = fromBase64url(presented, 32);
  return bytes !== null && constantTimeEqual(bytes, proofBytes(proofKey, role, transcript));
}

function deviceKey(deviceSecret: Uint8Array, info: string): Buffer {
  requireLength(deviceSecret, protocol.deviceSecretBytes, "deviceSecret");
  return deriveKey(deviceSecret, new Uint8Array(32), info);
}

/** The Bearer key of the describer routes. */
export function deriveDescriberKey(deviceSecret: Uint8Array): string {
  return `q3h_${toBase64url(deviceKey(deviceSecret, "q3hud/1 describer-key"))}`;
}

/** The key that signs the picture requests (httpSign.ts). */
export function deriveHttpKey(deviceSecret: Uint8Array): Buffer {
  return deviceKey(deviceSecret, "q3hud/1 http-auth");
}

export const randomNonce = (): Buffer => randomBytes(protocol.nonceBytes);
export const randomPairingSecret = (): Buffer => randomBytes(protocol.pairingSecretBytes);
export const randomCodeSalt = (): Buffer => randomBytes(protocol.codeSaltBytes);
export const randomHttpNonce = (): Buffer => randomBytes(protocol.httpNonceBytes);

/** Unformatted; show it with formatCode from pairUri.ts. */
export function randomCode(): string {
  const { codeAlphabet, codeLength } = protocol;
  return Array.from({ length: codeLength }, () => codeAlphabet.charAt(randomInt(codeAlphabet.length))).join("");
}

export function randomDeviceId(kind: "hs" | "pc"): string {
  return `${kind}_${randomBytes(8).toString("hex")}`;
}
