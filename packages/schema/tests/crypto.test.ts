import { hkdfSync } from "node:crypto";
import { describe, expect, it } from "vitest";

import {
  buildTranscript,
  constantTimeEqual,
  deriveCodeKey,
  deriveDescriberKey,
  deriveDeviceSecret,
  deriveHttpKey,
  deriveKey,
  deriveProofKey,
  fromBase64url,
  hmacSha256,
  lengthPrefixed,
  makeProof,
  randomCode,
  randomCodeSalt,
  randomDeviceId,
  randomHttpNonce,
  randomNonce,
  randomPairingSecret,
  sha256,
  verifyProof,
} from "../src/link/crypto.ts";
import type { HandshakeMode, TranscriptInput } from "../src/link/crypto.ts";
import {
  buildHttpMessage,
  NonceMemory,
  signHttpMessage,
  signHttpRequest,
  verifyHttpRequest,
} from "../src/link/httpSign.ts";
import vectors from "../vectors/handshake.json" with { type: "json" };

const hex = (text: string) => Buffer.from(text, "hex");

type HandshakeCase = (typeof vectors.handshakes)[number];

interface LooseInput {
  mode: string;
  pairingSecret?: { hex: string };
  deviceSecret?: { hex: string };
  code?: string;
  codeSalt?: { hex: string };
}

function compute(testCase: HandshakeCase) {
  const input = testCase.input as HandshakeCase["input"] & LooseInput;
  const mode = input.mode as HandshakeMode;
  const headsetNonce = hex(input.headsetNonce.hex);
  const pcNonce = hex(input.pcNonce.hex);
  const codeSalt = input.codeSalt && hex(input.codeSalt.hex);
  const ikm =
    mode === "pair-code"
      ? deriveCodeKey(input.code!, codeSalt!)
      : hex((mode === "resume" ? input.deviceSecret : input.pairingSecret)!.hex);
  const transcriptInput: TranscriptInput = { ...input, mode, headsetNonce, pcNonce, codeSalt };
  const transcript = buildTranscript(transcriptInput);
  const proofKey = deriveProofKey(ikm, headsetNonce, pcNonce);
  const deviceSecret = mode === "resume" ? ikm : deriveDeviceSecret(ikm, headsetNonce, pcNonce);
  return {
    ikm,
    transcriptInput,
    proofKey,
    transcript,
    expected: {
      transcriptHex: transcript.toString("hex"),
      ikmHex: ikm.toString("hex"),
      proofKeyHex: proofKey.toString("hex"),
      headsetProof: makeProof(proofKey, "headset", transcript),
      pcProof: makeProof(proofKey, "pc", transcript),
      deviceSecretHex: deviceSecret.toString("hex"),
      describerKey: deriveDescriberKey(deviceSecret),
      httpKeyHex: deriveHttpKey(deviceSecret).toString("hex"),
    },
  };
}

const caseNamed = (name: string) => vectors.handshakes.find((c) => c.name === name)!;

describe("primitives", () => {
  it("matches the RFC 4231 HMAC-SHA256 answers", () => {
    expect(hmacSha256(Buffer.alloc(20, 0x0b), Buffer.from("Hi There")).toString("hex")).toBe(
      "b0344c61d8db38535ca8afceaf0bf12b881dc200c9833da726e9376c2e32cff7",
    );
    expect(hmacSha256(Buffer.from("Jefe"), Buffer.from("what do ya want for nothing?")).toString("hex")).toBe(
      "5bdcc146bf60754e6a042426089575c75a003f089d2739839dec58b964ec3843",
    );
  });

  it("matches RFC 5869 test case 1", () => {
    for (const known of vectors.knownAnswers) {
      expect(hmacSha256(hex(known.saltHex), hex(known.ikmHex)).toString("hex")).toBe(known.prkHex);
      // The info of this case is not ASCII, so expand by hand; deriveKey is checked against Node below.
      const okm = hmacSha256(hex(known.prkHex), Buffer.concat([hex(known.infoHex), Buffer.of(1)]));
      expect(okm.toString("hex")).toBe(known.okm32Hex);
    }
  });

  it("derives the same key as HKDF", () => {
    const ikm = Buffer.alloc(32, 7);
    const salt = Buffer.alloc(64, 9);
    expect(deriveKey(ikm, salt, "q3hud/1 proof")).toEqual(
      Buffer.from(hkdfSync("sha256", ikm, salt, "q3hud/1 proof", 32)),
    );
  });

  it("prefixes each part with its byte length", () => {
    expect(lengthPrefixed("é", 10, new Uint8Array()).toString("hex")).toBe("0002c3a9000231300000");
  });

  it("decodes only base64url of the stated length", () => {
    expect(fromBase64url("AAECAw", 4)).toEqual(Buffer.of(0, 1, 2, 3));
    for (const bad of ["AAECAw==", "AAECA", "AAEC+w", "AAECAwQ"]) expect(fromBase64url(bad, 4)).toBeNull();
  });

  it("compares bytes of any length", () => {
    expect(constantTimeEqual(Buffer.of(1, 2), Buffer.of(1, 2))).toBe(true);
    expect(constantTimeEqual(Buffer.of(1, 2), Buffer.of(1, 3))).toBe(false);
    expect(constantTimeEqual(Buffer.of(1, 2), Buffer.of(1))).toBe(false);
  });

  it("makes random values of the protocol's sizes", () => {
    expect([randomNonce(), randomPairingSecret(), randomCodeSalt(), randomHttpNonce()].map((b) => b.length)).toEqual(
      [32, 16, 16, 16],
    );
    expect(randomCode()).toMatch(/^[0-9A-HJKMNP-TV-Z]{8}$/);
    expect(randomDeviceId("hs")).toMatch(/^hs_[0-9a-f]{16}$/);
    expect(randomNonce()).not.toEqual(randomNonce());
  });
});

describe("handshake vectors", () => {
  it.each(vectors.handshakes)("$name", (testCase) => {
    const result = compute(testCase);
    expect(result.expected).toEqual(testCase.expected);
    const { proofKey, transcript } = result;
    expect(verifyProof(proofKey, "headset", transcript, testCase.expected.headsetProof)).toBe(true);
    expect(verifyProof(proofKey, "pc", transcript, testCase.expected.pcProof)).toBe(true);
  });

  it.each(vectors.mustFail)("refuses $name", (failure) => {
    const testCase = caseNamed(failure.useCase);
    const { ikm, transcriptInput } = compute(testCase);
    const { pcNonceHex, mode, ...changes } = (failure.verifierChanges ?? {}) as {
      pcNonceHex?: string;
      mode?: HandshakeMode;
      pcId?: string;
      protocolMax?: number;
    };
    const verifier: TranscriptInput = {
      ...transcriptInput,
      ...changes,
      mode: mode ?? transcriptInput.mode,
      pcNonce: pcNonceHex ? hex(pcNonceHex) : transcriptInput.pcNonce,
    };
    const presented = failure.presentAsHeadsetProof ? testCase.expected.pcProof : testCase.expected.headsetProof;
    const proofKey = deriveProofKey(ikm, verifier.headsetNonce, verifier.pcNonce);
    expect(verifyProof(proofKey, "headset", buildTranscript(verifier), presented)).toBe(false);
  });

  it("refuses a proof that is not 32 bytes of base64url", () => {
    const { proofKey, transcript, expected } = compute(vectors.handshakes[0]!);
    for (const bad of ["", "AAAA", `${expected.headsetProof}A`, `${expected.headsetProof.slice(1)}=`]) {
      expect(verifyProof(proofKey, "headset", transcript, bad)).toBe(false);
    }
  });
});

const httpParts = (input: (typeof vectors.httpRequests)[number]["input"]) => ({
  ...input,
  nonce: hex(input.nonce.hex),
  body: hex(input.bodyHex),
});

describe("HTTP signing", () => {
  it.each(vectors.httpRequests)("$name", ({ input, expected }) => {
    const parts = httpParts(input);
    expect({
      bodySha256Hex: sha256(parts.body).toString("hex"),
      messageHex: buildHttpMessage(parts).toString("hex"),
      signature: signHttpMessage(hex(input.httpKeyHex), parts),
    }).toEqual(expected);
  });

  const key = Buffer.alloc(32, 3);
  const request = { method: "PUT", path: "/v1/scans/a/picture", deviceId: "hs_0011223344556677" };
  const body = Buffer.from("ffd8ff", "hex");
  const now = 1_798_675_200_000;
  const verify = (headers: Record<string, string>, nonces = new NonceMemory(), extra = {}) =>
    verifyHttpRequest({
      ...request,
      headers,
      body,
      nowMs: now,
      httpKeyFor: (id) => (id === request.deviceId ? key : undefined),
      nonces,
      ...extra,
    });
  const signed = (timeMs = now) => signHttpRequest(key, { ...request, timeMs, body });
  const bad = { ok: false, type: "bad-signature" };

  it("accepts a signed request once", () => {
    const nonces = new NonceMemory();
    const headers = signed();
    expect(verify(headers, nonces)).toEqual({ ok: true, deviceId: request.deviceId });
    expect(verify(headers, nonces)).toEqual(bad);
  });

  it("does not remember the nonce of a refused request", () => {
    const nonces = new NonceMemory();
    const headers = signed();
    expect(verify(headers, nonces, { path: "/v1/scans/b/picture" })).toEqual(bad);
    expect(verify(headers, nonces).ok).toBe(true);
  });

  it("refuses changes to anything signed", () => {
    expect(verify(signed(), undefined, { method: "GET" })).toEqual(bad);
    expect(verify(signed(), undefined, { body: Buffer.alloc(0) })).toEqual(bad);
    expect(verify({ ...signed(), "x-q3hud-time": String(now + 1) })).toEqual(bad);
    expect(verify({ ...signed(), "x-q3hud-nonce": randomHttpNonce().toString("base64url") })).toEqual(bad);
  });

  it("refuses unknown devices and missing or malformed headers", () => {
    expect(verify({ ...signed(), "x-q3hud-device": "hs_ffffffffffffffff" })).toEqual(bad);
    expect(verify({})).toEqual(bad);
    expect(verify({ ...signed(), "x-q3hud-time": "1e12" })).toEqual(bad);
    expect(verify({ ...signed(), "x-q3hud-signature": "AAAA" })).toEqual(bad);
  });

  it("allows 120 s of clock difference and no more", () => {
    expect(verify(signed(now - 120_000)).ok).toBe(true);
    expect(verify(signed(now + 120_000)).ok).toBe(true);
    expect(verify(signed(now - 120_001))).toEqual({ ok: false, type: "clock-skew" });
    expect(verify(signed(now + 120_001))).toEqual({ ok: false, type: "clock-skew" });
  });

  it("forgets a nonce after five minutes", () => {
    const nonces = new NonceMemory();
    const nonce = Buffer.alloc(16);
    nonces.remember("hs_a", nonce, now);
    expect(nonces.has("hs_a", nonce, now + 299_999)).toBe(true);
    expect(nonces.has("hs_b", nonce, now)).toBe(false);
    expect(nonces.has("hs_a", nonce, now + 300_000)).toBe(false);
  });
});
