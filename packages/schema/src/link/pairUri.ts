// Pure (no Node imports): the QR payload, the typed code and the local-address rule,
// docs/companion/protocol.md sections 2 and 3. Errors never contain the secret or a code.
import { protocol } from "../contract.ts";
import type { PeerKind } from "../contract.ts";
import { isDeviceId, peerPrefix } from "../ids.ts";

export interface PairOffer {
  /** One or two local IPv4 addresses, best first. */
  addresses: string[];
  port: number;
  /** The server offering: absent means "pc". */
  kind?: PeerKind;
  /** The server's device id, of the prefix of `kind`. */
  pcId: string;
  /** Empty when unknown. */
  pcName: string;
  secret: Uint8Array;
}

export type PairUriFailure = "not-pairing" | "version-unsupported" | "invalid";
export type PairUriResult =
  | { ok: true; value: PairOffer & { version: 1; kind: PeerKind } }
  | { ok: false; reason: PairUriFailure };

/** Four plain decimal numbers. Short, octal and hex spellings are refused. */
function parseIpv4(host: string): number[] | null {
  const parts = host.split(".");
  if (parts.length !== 4 || !parts.every((part) => /^(0|[1-9][0-9]{0,2})$/.test(part))) return null;
  const bytes = parts.map(Number);
  return bytes.every((byte) => byte <= 255) ? bytes : null;
}

/** The eight 16-bit groups, or null. A zone id (`%eth0`) is allowed and ignored. */
function parseIpv6(host: string): number[] | null {
  const address = host.replace(/%[0-9a-z._-]+$/, "");
  if (!/^[0-9a-f:.]+$/.test(address) || !address.includes(":")) return null;
  let canonical: string;
  try {
    // The URL parser validates and writes every spelling as hex groups with at most one "::".
    canonical = new URL(`http://[${address}]/`).hostname.slice(1, -1);
  } catch {
    return null;
  }
  const [head = "", tail] = canonical.split("::");
  const groups = (text: string) => (text === "" ? [] : text.split(":").map((g) => parseInt(g, 16)));
  const left = groups(head);
  if (tail === undefined) return left;
  const right = groups(tail);
  return [...left, ...new Array<number>(8 - left.length - right.length).fill(0), ...right];
}

function isLocalIpv4([a = 0, b = 0]: number[]): boolean {
  return (
    a === 127 ||
    a === 10 ||
    (a === 172 && b >= 16 && b <= 31) ||
    (a === 192 && b === 168) ||
    (a === 169 && b === 254) ||
    (a === 100 && b >= 64 && b <= 127) // carrier-grade and mesh VPN range
  );
}

function isLocalIpv6(groups: number[]): boolean {
  const [first = 0, , , , , sixth = 0, seventh = 0, eighth = 0] = groups;
  const zeroTo = (end: number) => groups.slice(0, end).every((g) => g === 0);
  if (zeroTo(7) && eighth === 1) return true; // ::1
  if (zeroTo(5) && sixth === 0xffff) {
    return isLocalIpv4([seventh >> 8, seventh & 255, eighth >> 8, eighth & 255]);
  }
  return (first & 0xfe00) === 0xfc00 || (first & 0xffc0) === 0xfe80;
}

/**
 * `LocalNetwork.IsLocalHost` of the headset: loopback, private and link-local IP addresses and
 * "localhost". Any other name is never local.
 */
export function isLocalHost(host: string): boolean {
  let text = host.trim().replace(/\.+$/, "").toLowerCase();
  if (text.startsWith("[") && text.endsWith("]")) text = text.slice(1, -1);
  const ipv4 = parseIpv4(text);
  if (ipv4 !== null) return isLocalIpv4(ipv4);
  const ipv6 = parseIpv6(text);
  if (ipv6 !== null) return isLocalIpv6(ipv6);
  return text === "localhost";
}

/** A pairing address: a local IPv4 literal, exactly as written. */
function isPairAddress(address: string): boolean {
  const bytes = parseIpv4(address);
  return bytes !== null && isLocalIpv4(bytes);
}

function areOfferFieldsValid(addresses: string[], port: number, pcId: string, kind: PeerKind): boolean {
  return (
    addresses.length >= 1 &&
    addresses.length <= 2 &&
    addresses.every(isPairAddress) &&
    Number.isInteger(port) &&
    port >= 1 &&
    port <= 65535 &&
    isDeviceId(pcId, peerPrefix(kind))
  );
}

const SECRET_CHARS = Math.ceil((protocol.pairingSecretBytes * 4) / 3);

function encodeSecret(secret: Uint8Array): string {
  return btoa(String.fromCharCode(...secret)).replaceAll("+", "-").replaceAll("/", "_").replace(/=+$/, "");
}

function decodeSecret(text: string): Uint8Array | null {
  if (text.length !== SECRET_CHARS || !/^[A-Za-z0-9_-]+$/.test(text)) return null;
  const binary = atob(text.replaceAll("-", "+").replaceAll("_", "/"));
  return Uint8Array.from(binary, (char) => char.charCodeAt(0));
}

/** The QR payload. The name is shortened by whole code points until the payload fits. */
export function buildPairUri(offer: PairOffer): string {
  const { addresses, port, pcId, secret, kind = "pc" } = offer;
  if (!areOfferFieldsValid(addresses, port, pcId, kind) || secret.length !== protocol.pairingSecretBytes) {
    throw new RangeError("invalid pairing offer");
  }
  const head = `${protocol.pairUriScheme}://pair?v=1&a=${addresses.join(",")}&p=${port}&i=${pcId}${kind === "phone" ? "&k=phone" : ""}`;
  const tail = `&s=${encodeSecret(secret)}`;
  // A lone surrogate cannot be percent-encoded, so it is dropped.
  const name = Array.from(offer.pcName).filter((char) => !/^[\ud800-\udfff]$/.test(char));
  let encodedName = "";
  for (; name.length > 0; name.pop()) {
    encodedName = `&n=${encodeURIComponent(name.join(""))}`;
    if (head.length + encodedName.length + tail.length <= protocol.pairUriMaxLength) break;
    encodedName = "";
  }
  return head + encodedName + tail;
}

function readParams(query: string): Map<string, string> | null {
  const params = new Map<string, string>();
  for (const pair of query.split("&")) {
    if (pair === "") continue;
    const equals = pair.indexOf("=");
    const key = equals < 0 ? pair : pair.slice(0, equals);
    if (params.has(key)) return null;
    params.set(key, equals < 0 ? "" : pair.slice(equals + 1));
  }
  return params;
}

function decodeName(encoded: string): string | null {
  try {
    return decodeURIComponent(encoded); // leaves "+" as it is
  } catch {
    return null;
  }
}

export function parsePairUri(uri: string): PairUriResult {
  const fail = (reason: PairUriFailure): PairUriResult => ({ ok: false, reason });
  const match = /^([a-z][a-z0-9+.-]*):\/\/([^/?#]*)(.*)$/is.exec(uri);
  const [, scheme = "", host = "", rest = ""] = match ?? [];
  if (scheme.toLowerCase() !== protocol.pairUriScheme || host.toLowerCase() !== "pair") {
    return fail("not-pairing");
  }
  if (!rest.startsWith("?") || rest.includes("#")) return fail("invalid");

  const params = readParams(rest.slice(1));
  const version = params?.get("v");
  if (params === null || version === undefined) return fail("invalid");
  if (version !== "1") return fail("version-unsupported");

  const addresses = (params.get("a") ?? "").split(",");
  const portText = params.get("p") ?? "";
  const port = /^[0-9]{1,5}$/.test(portText) ? Number(portText) : 0;
  const pcId = params.get("i") ?? "";
  const pcName = decodeName(params.get("n") ?? "");
  // A PC's offer has no `k`; writing it, even as `k=pc`, is not allowed.
  const k = params.get("k");
  const kind: PeerKind | null = k === undefined ? "pc" : k === "phone" ? "phone" : null;
  const secret = decodeSecret(params.get("s") ?? "");
  if (kind === null || !areOfferFieldsValid(addresses, port, pcId, kind) || pcName === null || secret === null) {
    return fail("invalid");
  }
  return { ok: true, value: { version: 1, kind, addresses, port, pcId, pcName, secret } };
}

/**
 * The typed code as the protocol reads it: uppercase, no spaces or hyphens, O as 0, I and L as 1.
 * Null unless that leaves a whole code.
 */
export function normaliseCode(typed: string): string | null {
  const code = typed
    .replace(/[a-z]/g, (char) => char.toUpperCase()) // ASCII only, as ToUpperInvariant would
    .replace(/[ -]/g, "")
    .replaceAll("O", "0")
    .replace(/[IL]/g, "1");
  const valid =
    code.length === protocol.codeLength && Array.from(code).every((char) => protocol.codeAlphabet.includes(char));
  return valid ? code : null;
}

/** A normalised code as shown to the wearer: `7K3M-9QXT`. */
export function formatCode(code: string): string {
  const half = protocol.codeLength / 2;
  return `${code.slice(0, half)}-${code.slice(half)}`;
}
