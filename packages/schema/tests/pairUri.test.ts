import { describe, expect, it } from "vitest";

import { buildPairUri, formatCode, isLocalHost, normaliseCode, parsePairUri } from "../src/link/pairUri.ts";
import type { PairOffer } from "../src/link/pairUri.ts";
import vectors from "../vectors/handshake.json" with { type: "json" };

const offer: PairOffer = {
  addresses: ["192.168.1.20", "10.0.0.5"],
  port: 47800,
  pcId: "pc_ffeeddccbbaa9988",
  pcName: "Workshop PC",
  secret: Uint8Array.from({ length: 16 }, (_, i) => i),
};
const longest = { ...offer, addresses: ["192.168.100.200", "192.168.200.100"], port: 65535 };

const parsed = (uri: string) => {
  const result = parsePairUri(uri);
  if (!result.ok) throw new Error(result.reason);
  return result.value;
};

describe("parsePairUri vectors", () => {
  it.each(vectors.pairingUris)("$name", ({ uri, expected }) => {
    const result = parsePairUri(uri);
    const actual = result.ok
      ? {
          ok: true,
          value: {
            version: result.value.version,
            addresses: result.value.addresses,
            port: result.value.port,
            pcId: result.value.pcId,
            pcName: result.value.pcName,
            secretHex: Buffer.from(result.value.secret).toString("hex"),
          },
        }
      : result;
    expect(actual).toEqual(expected);
  });

  it.each([
    "q3hud://pair",
    "q3hud://pair/x?v=1",
    "q3hud://pair?a=192.168.1.20",
    buildPairUri(offer).replace("Workshop", "%E0%A4"),
    buildPairUri(offer).replace("10.0.0.5", "10.1"),
    buildPairUri(offer).replace("10.0.0.5", "10.0.0.5,10.0.0.6"),
    buildPairUri(offer).replace("p=47800", "p=0"),
    buildPairUri(offer).replace("pc_", "hs_"),
    `${buildPairUri(offer)}=`,
    `${buildPairUri(offer)}&z=1&z=2`,
  ])("calls %# invalid", (uri) => {
    expect(parsePairUri(uri)).toEqual({ ok: false, reason: "invalid" });
  });

  it("ignores other hosts", () => {
    expect(parsePairUri("q3hud://pairing?v=1")).toEqual({ ok: false, reason: "not-pairing" });
  });
});

describe("buildPairUri", () => {
  it("writes the documented payload", () => {
    expect(buildPairUri(offer)).toBe(vectors.pairingUris[0]!.uri);
    expect(buildPairUri({ ...offer, pcName: "" })).toBe(vectors.pairingUris[2]!.uri);
  });

  it("leaves 22 characters for the name at full address length", () => {
    const uri = buildPairUri({ ...longest, pcName: "N".repeat(64) });
    expect(uri).toBe(vectors.pairingUris[1]!.uri);
    expect(uri).toHaveLength(130);
  });

  it("shortens the name by whole characters", () => {
    for (const name of ["é".repeat(20), "😀".repeat(20), "a b&c=d#e+f%".repeat(5)]) {
      const uri = buildPairUri({ ...longest, pcName: name });
      expect(uri.length).toBeLessThanOrEqual(130);
      const { pcName } = parsed(uri);
      expect(name.startsWith(pcName)).toBe(true);
      expect(pcName).not.toBe("");
      expect(pcName).not.toMatch(/[\ud800-\udbff]$/);
    }
  });

  it("drops lone surrogates", () => {
    expect(parsed(buildPairUri({ ...offer, pcName: "a\ud800b" })).pcName).toBe("ab");
  });

  it("round-trips any secret", () => {
    const secret = Uint8Array.from({ length: 16 }, (_, i) => 255 - i);
    expect(parsed(buildPairUri({ ...offer, secret })).secret).toEqual(secret);
  });

  it.each<Partial<PairOffer>>([
    { addresses: [] },
    { addresses: ["8.8.8.8"] },
    { addresses: ["fe80::1"] },
    { port: 0 },
    { pcId: "pc_1" },
    { secret: new Uint8Array(15) },
  ])("refuses a bad offer %#", (change) => {
    expect(() => buildPairUri({ ...offer, ...change })).toThrow("invalid pairing offer");
  });
});

describe("phone pairing", () => {
  interface PhoneCase {
    name: string;
    uri: string;
    expected: { ok: boolean; reason?: string; value?: Record<string, unknown> };
  }
  const cases = vectors.phonePairingUris as PhoneCase[];
  const phone: PairOffer = {
    ...offer,
    kind: "phone",
    pcId: "ph_8899aabbccddeeff",
    addresses: ["192.168.43.1"],
    pcName: "Pixel 9",
  };

  it.each(cases)("$name", ({ uri, expected }) => {
    const result = parsePairUri(uri);
    if (!result.ok) return expect(result).toEqual(expected);
    const { secret, ...value } = result.value;
    expect({ ok: true, value: { ...value, secretHex: Buffer.from(secret).toString("hex") } }).toEqual(expected);
  });

  it("writes the documented payloads", () => {
    expect(buildPairUri(phone)).toBe(cases[0]!.uri);
    expect(buildPairUri({ ...phone, addresses: longest.addresses, port: longest.port, pcName: "N".repeat(64) })).toBe(cases[1]!.uri);
  });

  it("gives a PC's offer the kind pc", () => {
    expect(parsed(buildPairUri({ ...offer, kind: "pc" }))).toMatchObject({ kind: "pc" });
    expect(buildPairUri({ ...offer, kind: "pc" })).toBe(buildPairUri(offer));
  });

  it.each<Partial<PairOffer>>([{ kind: "pc" }, { pcId: offer.pcId }])("refuses an id of the other kind %#", (change) => {
    expect(() => buildPairUri({ ...phone, ...change })).toThrow("invalid pairing offer");
  });
});

describe("isLocalHost", () => {
  it.each([
    "10.0.0.0", "10.255.255.255", "172.16.0.1", "172.31.255.255", "192.168.0.1", "169.254.1.1",
    "100.64.0.1", "100.127.255.255", "127.0.0.1", "127.8.8.8", "::1", "0:0:0:0:0:0:0:1", "fc00::1",
    "fdff:ffff::1", "fe80::1", "febf::1", "fe80::1%eth0", "[fe80::1]", "::ffff:192.168.1.1",
    "::ffff:a00:1", "localhost", "LocalHost.", " 192.168.1.1 ",
  ])("accepts %s", (host) => {
    expect(isLocalHost(host)).toBe(true);
  });

  it.each([
    "8.8.8.8", "9.255.255.255", "11.0.0.0", "172.15.255.255", "172.32.0.0", "192.169.0.1",
    "169.253.0.1", "100.63.255.255", "100.128.0.0", "0.0.0.0", "::", "2001:db8::1", "fbff::1",
    "fec0::1", "::ffff:8.8.8.8", "::192.168.1.1", "mypc.local", "example.com", "localhost.example.com",
    "10.1", "010.0.0.1", "192.168.1.256", "fe80:::1", "", "[]",
  ])("rejects %j", (host) => {
    expect(isLocalHost(host)).toBe(false);
  });
});

describe("typed code", () => {
  it.each(vectors.codeNormalisation)("normalises $typed", ({ typed, expected }) => {
    expect(normaliseCode(typed)).toBe(expected);
  });

  it("does not fold non-ASCII letters into the alphabet", () => {
    expect(normaliseCode("ı1234567")).toBeNull();
  });

  it("shows a code in two halves", () => {
    expect(formatCode("7K3M9QXT")).toBe("7K3M-9QXT");
  });
});
