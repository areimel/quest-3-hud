import { readFileSync } from "node:fs";
import { protocol } from "@quest3hud/schema/contract";
import type { LinkMessage } from "@quest3hud/schema/link/messages";
import { describe, expect, it } from "vitest";
import { createHandshake, WRONG_PROOF_DELAY_MS } from "../../src/link/handshake.ts";
import type { HandshakeDeps, HandshakeStep } from "../../src/link/handshake.ts";
import { createOfferBook } from "../../src/link/offers.ts";

interface Vector {
  name: string;
  input: {
    mode: "pair-qr" | "pair-code" | "resume";
    protocolMin: number;
    protocolMax: number;
    deviceId: string;
    pcId: string;
    code?: string;
    codeSalt?: { hex: string };
    pairingSecret?: { hex: string };
    deviceSecret?: { hex: string };
    headsetNonce: { base64url: string };
    pcNonce: { hex: string; base64url: string };
  };
  expected: { headsetProof: string; pcProof: string; deviceSecretHex: string };
}

const vectors = JSON.parse(
  readFileSync(new URL("../../../schema/vectors/handshake.json", import.meta.url), "utf8"),
) as { handshakes: Vector[] };
const hex = (text: string) => Buffer.from(text, "hex");
const vector = (name: string) => vectors.handshakes.find((v) => v.name === name)!;
const QR = vector("pair by QR code");
const CODE = vector("pair by typed code");
const RESUME = vector("reconnect with a fixed device secret");

function setup(from: Vector, over: Partial<HandshakeDeps> = {}) {
  const { input } = from;
  const clock = { time: 1000 };
  const offers = createOfferBook(() => clock.time, {
    secret: () => hex(input.pairingSecret?.hex ?? "00".repeat(16)),
    code: () => input.code ?? "7K3M9QXT",
    codeSalt: () => hex(input.codeSalt?.hex ?? "00".repeat(16)),
  });
  offers.create();
  const deps: HandshakeDeps = {
    pcId: input.pcId,
    pcName: async () => "Workshop PC",
    appVersion: "0.1.0",
    offers,
    deviceSecret: async () => (input.deviceSecret ? hex(input.deviceSecret.hex) : null),
    welcomeAddress: () => ({ addresses: ["192.168.1.20"], port: 47800 }),
    nonce: () => hex(input.pcNonce.hex),
    ...over,
  };
  return { deps, offers, clock, handshake: createHandshake(deps) };
}

const helloOf = ({ input }: Vector): LinkMessage => ({
  type: "hello",
  protocolMin: input.protocolMin,
  protocolMax: input.protocolMax,
  mode: input.mode,
  deviceId: input.deviceId,
  deviceName: "Quest 3",
  appVersion: "0.1.0",
  nonce: input.headsetNonce.base64url,
});
const auth = (proof: string): LinkMessage => ({ type: "auth", proof });
const wrong = "A".repeat(43);

function rejected(step: HandshakeStep) {
  if (step.kind !== "reject") throw new Error(`expected a rejection, got ${step.kind}`);
  return { ...step.send, close: step.closeCode, delayMs: step.delayMs };
}

async function run(from: Vector, proof: string, over?: Partial<HandshakeDeps>) {
  const { handshake } = setup(from, over);
  await handshake.receive(helloOf(from));
  return handshake.receive(auth(proof));
}

describe("handshake", () => {
  it.each(vectors.handshakes)("matches the vector: $name", async (from) => {
    const { handshake } = setup(from);
    const first = await handshake.receive(helloOf(from));
    expect(first).toMatchObject({
      kind: "continue",
      send: { type: "challenge", pcId: from.input.pcId, nonce: from.input.pcNonce.base64url },
    });
    expect("codeSalt" in (first as { send: object }).send).toBe(from.input.mode === "pair-code");
    const last = await handshake.receive(auth(from.expected.headsetProof));
    expect(last).toMatchObject({
      kind: "accept",
      send: { type: "welcome", proof: from.expected.pcProof },
    });
    const { peer } = last as Extract<HandshakeStep, { kind: "accept" }>;
    expect(Buffer.from(peer.deviceSecret).toString("hex")).toBe(from.expected.deviceSecretHex);
  });

  it("refuses the PC's proof, another PC id, another mode and a replay", async () => {
    expect(rejected(await run(QR, QR.expected.pcProof)).code).toBe("bad-proof");
    const otherPc = await run(RESUME, RESUME.expected.headsetProof, { pcId: "pc_0000000000000000" });
    expect(rejected(otherPc).code).toBe("bad-proof");
    const replay = await run(RESUME, RESUME.expected.headsetProof, {
      nonce: () => Buffer.alloc(32, 7),
    });
    expect(rejected(replay)).toMatchObject({
      code: "bad-proof",
      close: 4401,
      delayMs: WRONG_PROOF_DELAY_MS,
    });
    expect(rejected(replay)).not.toHaveProperty("attemptsLeft");
  });

  it("counts wrong codes, locks after three and leaves the QR way open", async () => {
    const { deps, offers } = setup(CODE);
    const attempt = async () => {
      const handshake = createHandshake(deps);
      const first = await handshake.receive(helloOf(CODE));
      return first.kind === "reject" ? first : handshake.receive(auth(wrong));
    };
    for (const attemptsLeft of [2, 1, 0]) {
      expect(rejected(await attempt())).toMatchObject({ code: "bad-proof", attemptsLeft });
    }
    expect(rejected(await attempt())).toMatchObject({ code: "code-locked", close: 4401 });
    expect(offers.status().offer).toBe("locked");
    const qr = createHandshake(deps);
    const step = await qr.receive({ ...helloOf(CODE), mode: "pair-qr" } as LinkMessage);
    expect(step.kind).toBe("continue");
  });

  it("does not give a connection opened before the lock a fourth try", async () => {
    const { deps } = setup(CODE);
    const open = await Promise.all(
      [0, 1, 2, 3].map(async () => {
        const handshake = createHandshake(deps);
        await handshake.receive(helloOf(CODE));
        return handshake;
      }),
    );
    for (const handshake of open.slice(0, 3)) await handshake.receive(auth(wrong));
    const last = await open[3]!.receive(auth(CODE.expected.headsetProof));
    expect(rejected(last).code).toBe("code-locked");
  });

  it("takes an offer once, and not after it expired, was cancelled or replaced", async () => {
    const used = setup(QR);
    const second = createHandshake(used.deps);
    await used.handshake.receive(helloOf(QR));
    await second.receive(helloOf(QR));
    expect((await used.handshake.receive(auth(QR.expected.headsetProof))).kind).toBe("accept");
    expect(rejected(await second.receive(auth(QR.expected.headsetProof))).code).toBe("pairing-closed");
    expect(used.offers.status().offer).toBe("used");
    expect(rejected(await createHandshake(used.deps).receive(helloOf(QR))).code).toBe("pairing-closed");

    const expired = setup(QR);
    await expired.handshake.receive(helloOf(QR));
    expired.clock.time += protocol.offerLifetimeMs;
    const late = await expired.handshake.receive(auth(QR.expected.headsetProof));
    expect(rejected(late)).toMatchObject({ code: "pairing-closed", close: 4401 });
    expect(expired.offers.status().offer).toBe("expired");

    const replaced = setup(QR);
    await replaced.handshake.receive(helloOf(QR));
    replaced.offers.create();
    const stale = await replaced.handshake.receive(auth(QR.expected.headsetProof));
    expect(rejected(stale).code).toBe("pairing-closed");
    replaced.offers.cancel();
    expect(replaced.offers.status()).toEqual({ offer: "none", expiresAtMs: null });
  });

  it("refuses a headset it does not know, also one forgotten mid-way", async () => {
    const unknown = setup(RESUME, { deviceSecret: async () => null });
    expect(rejected(await unknown.handshake.receive(helloOf(RESUME)))).toMatchObject({
      code: "unknown-device",
      close: 4401,
    });
    let secret: Buffer | null = hex(RESUME.input.deviceSecret!.hex);
    const forgotten = setup(RESUME, { deviceSecret: async () => secret });
    await forgotten.handshake.receive(helloOf(RESUME));
    secret = null;
    const step = await forgotten.handshake.receive(auth(RESUME.expected.headsetProof));
    expect(rejected(step).code).toBe("unknown-device");
  });

  it("negotiates the version", async () => {
    const newer = { ...helloOf(QR), protocolMin: 2, protocolMax: 3 } as LinkMessage;
    expect(rejected(await setup(QR).handshake.receive(newer))).toMatchObject({
      code: "version-unsupported",
      close: 4406,
      protocolMin: 1,
      protocolMax: 1,
    });
    const backwards = { ...helloOf(QR), protocolMin: 2, protocolMax: 1 } as LinkMessage;
    expect(rejected(await setup(QR).handshake.receive(backwards)).code).toBe("bad-message");
  });

  it("ends on the wrong message, a long one, junk and a timeout", async () => {
    const early = await setup(QR).handshake.receive(auth(wrong));
    expect(rejected(early)).toMatchObject({ code: "bad-message", close: 4400 });
    const long = `{"type":"hello","x":"${"x".repeat(protocol.maxMessageBytesBeforeAuth)}"}`;
    expect(rejected(await setup(QR).handshake.receiveText(long))).toMatchObject({
      code: "too-large",
      close: 4413,
    });
    expect(rejected(await setup(QR).handshake.receiveText("{")).code).toBe("bad-message");

    const { handshake } = setup(QR);
    expect(handshake.timeoutMs).toBe(protocol.handshakeStepTimeoutMs);
    await handshake.receive(helloOf(QR));
    expect(handshake.timeoutMs).toBe(protocol.authTimeoutMs);
    expect(rejected(handshake.timedOut())).toMatchObject({ code: "timeout", close: 4408 });
    const after = await handshake.receive(auth(QR.expected.headsetProof));
    expect(after.kind).toBe("reject");
  });
});
