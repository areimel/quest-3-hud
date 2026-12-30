// Node-only. Signing and checking of the picture requests, docs/companion/protocol.md section 2.3.
import contract from "../../hud-contract.json" with { type: "json" };
import {
  constantTimeEqual,
  fromBase64url,
  hmacSha256,
  lengthPrefixed,
  randomHttpNonce,
  sha256,
  toBase64url,
} from "./crypto.ts";

const { protocol } = contract;

export const HTTP_HEADERS = {
  device: "x-q3hud-device",
  time: "x-q3hud-time",
  nonce: "x-q3hud-nonce",
  signature: "x-q3hud-signature",
} as const;

export interface HttpRequestParts {
  method: string;
  /** Exactly as in the request line. */
  path: string;
  deviceId: string;
  timeMs: number;
  nonce: Uint8Array;
  body: Uint8Array;
}

export function buildHttpMessage(parts: HttpRequestParts): Buffer {
  return lengthPrefixed(
    "q3hud-http/1",
    parts.method,
    parts.path,
    parts.deviceId,
    parts.timeMs,
    parts.nonce,
    sha256(parts.body),
  );
}

export function signHttpMessage(httpKey: Uint8Array, parts: HttpRequestParts): string {
  return toBase64url(hmacSha256(httpKey, buildHttpMessage(parts)));
}

/** The four headers of a signed request, with lowercase names. */
export function signHttpRequest(
  httpKey: Uint8Array,
  request: { method: string; path: string; deviceId: string; timeMs: number; body?: Uint8Array },
): Record<string, string> {
  const nonce = randomHttpNonce();
  const signature = signHttpMessage(httpKey, { ...request, nonce, body: request.body ?? new Uint8Array() });
  return {
    [HTTP_HEADERS.device]: request.deviceId,
    [HTTP_HEADERS.time]: String(request.timeMs),
    [HTTP_HEADERS.nonce]: toBase64url(nonce),
    [HTTP_HEADERS.signature]: signature,
  };
}

/** Nonces of accepted requests, per device, for as long as the protocol requires. */
export class NonceMemory {
  readonly #expiry = new Map<string, number>();

  has(deviceId: string, nonce: Uint8Array, nowMs: number): boolean {
    const expiresAt = this.#expiry.get(nonceKey(deviceId, nonce));
    return expiresAt !== undefined && expiresAt > nowMs;
  }

  remember(deviceId: string, nonce: Uint8Array, nowMs: number): void {
    for (const [key, expiresAt] of this.#expiry) {
      if (expiresAt <= nowMs) this.#expiry.delete(key);
    }
    this.#expiry.set(nonceKey(deviceId, nonce), nowMs + protocol.httpNonceMemoryMs);
  }
}

// Keyed by the decoded bytes: two base64url texts can decode to the same nonce.
function nonceKey(deviceId: string, nonce: Uint8Array): string {
  return `${deviceId} ${toBase64url(nonce)}`;
}

export type HttpVerification =
  | { ok: true; deviceId: string }
  | { ok: false; type: "bad-signature" | "clock-skew" };

export interface VerifyHttpOptions {
  method: string;
  path: string;
  /** As Node gives them: lowercase names. */
  headers: Record<string, string | string[] | undefined>;
  body: Uint8Array;
  nowMs: number;
  /** Undefined for a device the PC does not know. */
  httpKeyFor: (deviceId: string) => Uint8Array | undefined;
  nonces: NonceMemory;
}

/** Checks in the protocol's order: device, clock, replay, signature. Answer 401 with `type` on failure. */
export function verifyHttpRequest(options: VerifyHttpOptions): HttpVerification {
  const refused: HttpVerification = { ok: false, type: "bad-signature" };
  const header = (name: string): string => {
    const value = options.headers[name];
    return typeof value === "string" ? value : "";
  };

  const deviceId = header(HTTP_HEADERS.device);
  const httpKey = options.httpKeyFor(deviceId);
  if (httpKey === undefined) return refused;

  const time = header(HTTP_HEADERS.time);
  const timeMs = Number(time);
  if (!/^(0|[1-9][0-9]*)$/.test(time) || !Number.isSafeInteger(timeMs)) return refused;
  if (Math.abs(options.nowMs - timeMs) > protocol.httpMaxSkewMs) return { ok: false, type: "clock-skew" };

  const nonce = fromBase64url(header(HTTP_HEADERS.nonce), protocol.httpNonceBytes);
  if (nonce === null || options.nonces.has(deviceId, nonce, options.nowMs)) return refused;

  const signature = fromBase64url(header(HTTP_HEADERS.signature), 32);
  const { method, path, body } = options;
  const expected = hmacSha256(httpKey, buildHttpMessage({ method, path, deviceId, timeMs, nonce, body }));
  if (signature === null || !constantTimeEqual(signature, expected)) return refused;

  options.nonces.remember(deviceId, nonce, options.nowMs);
  return { ok: true, deviceId };
}
