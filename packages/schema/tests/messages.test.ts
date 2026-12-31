import { describe, expect, it } from "vitest";
import { ERROR_CODES, MESSAGE_TYPES, REJECT_CODES, CLOSE_CODES, protocol } from "../src/contract.ts";
import {
  ERROR_CLOSE_CODES, encodeLinkMessage, isIgnorableMessage, linkMessageSchema, parseLinkMessage, utf8ByteLength,
  type LinkMessage,
} from "../src/link/messages.ts";
import handshake from "../vectors/handshake.json" with { type: "json" };
import sensors from "../vectors/sensors.json" with { type: "json" };

// Each example is copied from docs/companion/protocol.md section 9, numbered as there (16 is the
// first valid sensors.data vector, which holds the same values). The two
// placeholders "<43 characters of base64url>" are replaced by a 43-character value, the length
// the protocol gives for a 32-byte proof.
const PROOF = "A".repeat(43);

const EXAMPLES: [number, string][] = [
  [1, `{ "type": "hello", "protocolMin": 1, "protocolMax": 1, "mode": "pair-qr", "deviceId": "hs_0011223344556677", "deviceName": "Quest 3", "appVersion": "0.1.0", "nonce": "ICEiIyQlJicoKSorLC0uLzAxMjM0NTY3ODk6Ozw9Pj8" }`],
  [2, `{ "type": "challenge", "protocol": 1, "pcId": "pc_ffeeddccbbaa9988", "pcName": "Workshop PC", "nonce": "QEFCQ0RFRkdISUpLTE1OT1BRUlNUVVZXWFlaW1xdXl8", "codeSalt": "oKGio6SlpqeoqaqrrK2urw" }`],
  [3, `{ "type": "auth", "proof": "${PROOF}" }`],
  [4, `{ "type": "welcome", "proof": "${PROOF}", "addresses": ["192.168.1.20", "10.0.0.5"], "port": 47800, "appVersion": "0.1.0" }`],
  [5, `{ "type": "ping", "sentMs": 1798675199500 }`],
  [6, `{ "type": "pong", "sentMs": 1798675199500, "pcMs": 1798675200012 }`],
  [7, `{ "type": "sync.manifest", "docs": { "timer": { "t": 1798675200000, "d": "hs_0011223344556677" }, "notes/bench": { "t": 0, "d": "hs_0011223344556677" } } }`],
  [8, `{ "type": "sync.docs", "seq": 3, "docs": [
  { "id": "notes/bench", "rev": { "t": 1798675200500, "d": "pc_ffeeddccbbaa9988" }, "body": { "id": "bench", "name": "Bench", "lines": [ { "text": "Unplug iron when done", "isCheckbox": true, "done": true } ] } },
  { "id": "scan/3f2a9c0e5b7d4e1f8a6b0c9d8e7f6a5b", "rev": { "t": 1798675200501, "d": "pc_ffeeddccbbaa9988" }, "deleted": true }
] }`],
  [9, `{ "type": "sync.done", "count": 12 }`],
  [10, `{ "type": "sync.reject", "seq": 3, "docs": [ { "id": "notes/bench", "rev": { "t": 1798675200500, "d": "pc_ffeeddccbbaa9988" }, "code": "limit", "message": "lines: more than 30" } ] }`],
  [11, `{ "type": "sync.ack", "seq": 3 }`],
  [12, `{ "type": "pictures.want", "ids": ["3f2a9c0e5b7d4e1f8a6b0c9d8e7f6a5b"] }`],
  [13, `{ "type": "unpair" }`],
  [14, `{ "type": "error", "code": "bad-proof", "message": "The proof was wrong.", "attemptsLeft": 2 }`],
  [15, `{ "type": "sensors.sub", "groups": ["location", "heading", "steps", "battery", "signal"], "locationRate": "live" }`],
  [16, JSON.stringify(sensors.data.valid[0]!.message)],
  [17, `{ "type": "sensors.align", "atMs": 1798675200000 }`],
];

/** Section 4.5, with the close code each error ends the socket with. */
const CLOSE_TABLE: [string, number][] = [
  ["bad-message", 4400], ["version-unsupported", 4406], ["pairing-closed", 4401], ["code-locked", 4401],
  ["bad-proof", 4401], ["unknown-device", 4401], ["timeout", 4408], ["too-large", 4413], ["internal", 4500],
];

const example = (number: number): Record<string, unknown> => {
  const found = EXAMPLES.find(([n]) => n === number);
  if (!found) throw new Error(`No example ${number}`);
  return JSON.parse(found[1]) as Record<string, unknown>;
};

/** Fields that protocol section 9 marks as optional. Every other field must be present. */
const OPTIONAL_FIELDS: Record<string, string[]> = {
  challenge: ["codeSalt", "kind"],
  welcome: ["docKinds"],
  ping: ["linkMs"],
  "sensors.sub": ["locationRate"],
  "sensors.data": ["location", "heading", "steps", "battery", "signal"],
  error: ["attemptsLeft", "protocolMin", "protocolMax"],
};

/** A valid sync.docs body entry, for the docs-entry tests. */
const REV = { t: 1798675200500, d: "pc_ffeeddccbbaa9988" };
const BODY = { id: "bench", name: "Bench", lines: [] };
const docsWith = (doc: Record<string, unknown>) => ({ type: "sync.docs", seq: 1, docs: [{ id: "notes/bench", rev: REV, ...doc }] });
/** The one entry of the section 9 sync.reject example. */
const rejectDoc = (): Record<string, unknown> => (example(10).docs as Record<string, unknown>[])[0] ?? {};

describe("section 9 examples", () => {
  it.each(EXAMPLES)("example %i parses and round-trips", (_number, text) => {
    const parsed = parseLinkMessage(text);
    expect(parsed.ok).toBe(true);
    if (!parsed.ok) return;
    expect(parsed.message).toEqual(JSON.parse(text));
    const encoded = encodeLinkMessage(parsed.message);
    expect(JSON.parse(encoded)).toEqual(JSON.parse(text));
    expect(parseLinkMessage(encoded)).toEqual({ ok: true, message: parsed.message });
  });

  it("the examples cover every type in the contract, and nothing else", () => {
    const types = EXAMPLES.map(([, text]) => (JSON.parse(text) as { type: string }).type);
    expect(new Set(types)).toEqual(new Set(MESSAGE_TYPES));
    expect(types).toHaveLength(MESSAGE_TYPES.length);
  });
});

describe("required fields", () => {
  it.each(EXAMPLES)("example %i fails without each required field", (number) => {
    const full = example(number);
    const type = full.type as string;
    const optional = OPTIONAL_FIELDS[type] ?? [];
    for (const field of Object.keys(full)) {
      if (field === "type" || optional.includes(field)) continue;
      const copy = { ...full };
      delete copy[field];
      expect(linkMessageSchema.safeParse(copy).success, `${type} without ${field}`).toBe(false);
      expect(parseLinkMessage(JSON.stringify(copy))).toEqual({ ok: false, code: "bad-message" });
    }
  });

  it("the optional fields may be left out", () => {
    expect(linkMessageSchema.safeParse({ ...example(2), codeSalt: undefined }).success).toBe(true);
    const { attemptsLeft: _drop, ...noAttempts } = example(14);
    expect(linkMessageSchema.safeParse(noAttempts).success).toBe(true);
  });
});

describe("sync.docs entries", () => {
  it("accepts a body alone", () => {
    expect(linkMessageSchema.safeParse(docsWith({ body: BODY })).success).toBe(true);
  });

  it("accepts deleted: true alone", () => {
    expect(linkMessageSchema.safeParse(docsWith({ deleted: true })).success).toBe(true);
  });

  it("rejects both body and deleted: true", () => {
    expect(linkMessageSchema.safeParse(docsWith({ body: BODY, deleted: true })).success).toBe(false);
  });

  it("rejects neither body nor deleted", () => {
    expect(linkMessageSchema.safeParse(docsWith({})).success).toBe(false);
    expect(linkMessageSchema.safeParse(docsWith({ deleted: false }))).toMatchObject({ success: false });
  });

  it("treats a null body as absent", () => {
    expect(linkMessageSchema.safeParse(docsWith({ body: null, deleted: true })).success).toBe(true);
    expect(linkMessageSchema.safeParse(docsWith({ body: null })).success).toBe(false);
  });

  it("keeps the body as received, unvalidated", () => {
    const odd = { anything: [1, "two"], id: 7 };
    const parsed = linkMessageSchema.parse(docsWith({ body: odd }));
    expect(parsed.type === "sync.docs" && parsed.docs[0]?.body).toEqual(odd);
  });
});

describe("sync.docs as a whole", () => {
  const entry = (id: string) => ({ id, rev: REV, deleted: true });
  const many = (count: number) => ({
    type: "sync.docs",
    seq: 1,
    docs: Array.from({ length: count }, (_, i) => entry(`notes/n${i}`)),
  });

  it("takes at most the contract's number of documents", () => {
    expect(linkMessageSchema.safeParse(many(protocol.maxDocumentsPerMessage)).success).toBe(true);
    expect(parseLinkMessage(JSON.stringify(many(protocol.maxDocumentsPerMessage + 1)))).toEqual({ ok: false, code: "bad-message" });
  });

  it.each([
    ["the same id", "notes/bench", "notes/bench"],
    ["ids that differ only in case", "notes/bench", "notes/Bench"],
  ])("refuses %s twice", (_name, first, second) => {
    const message = { type: "sync.docs", seq: 1, docs: [entry(first), entry(second)] };
    expect(parseLinkMessage(JSON.stringify(message))).toEqual({ ok: false, code: "bad-message" });
  });

  it("takes one key under two kinds", () => {
    const message = { type: "sync.docs", seq: 1, docs: [entry("notes/a"), entry("scan/a")] };
    expect(linkMessageSchema.safeParse(message).success).toBe(true);
  });
});

describe("size limit", () => {
  const limit = protocol.maxMessageBytes;
  const ping = JSON.stringify({ type: "ping", sentMs: 1 });

  it("accepts a message of exactly the limit, measured in bytes", () => {
    const padded = ping + " ".repeat(limit - ping.length);
    expect(utf8ByteLength(padded)).toBe(limit);
    expect(parseLinkMessage(padded).ok).toBe(true);
  });

  it("rejects one byte over the limit as too-large", () => {
    expect(parseLinkMessage(`${ping} ${" ".repeat(limit - ping.length)}`)).toEqual({ ok: false, code: "too-large" });
  });

  it("counts multi-byte characters by their UTF-8 length", () => {
    // 600,000 units of "é" are 1,200,000 bytes: over the limit, though only 600,000 units long.
    const text = `{"type":"unpair","note":"${"é".repeat(600_000)}"}`;
    expect(text.length).toBeLessThan(limit);
    expect(parseLinkMessage(text)).toEqual({ ok: false, code: "too-large" });
  });

  it("utf8ByteLength counts 1, 2, 3 and 4 byte characters", () => {
    expect(utf8ByteLength("a")).toBe(1);
    expect(utf8ByteLength("é")).toBe(2);
    expect(utf8ByteLength("€")).toBe(3);
    expect(utf8ByteLength("😀")).toBe(4);
  });

  it("encodeLinkMessage refuses a message over the limit", () => {
    const huge: LinkMessage = { type: "sync.docs", seq: 1, docs: [{ id: "notes/x", rev: REV, body: "x".repeat(limit) }] };
    expect(() => encodeLinkMessage(huge)).toThrow(RangeError);
  });
});

describe("reading text", () => {
  it("invalid JSON is bad-message", () => {
    expect(parseLinkMessage("{ not json")).toEqual({ ok: false, code: "bad-message" });
    expect(parseLinkMessage("")).toEqual({ ok: false, code: "bad-message" });
  });

  it("a non-object is bad-message", () => {
    expect(parseLinkMessage("null")).toEqual({ ok: false, code: "bad-message" });
    expect(parseLinkMessage("[1]")).toEqual({ ok: false, code: "bad-message" });
  });

  it("an unknown type is bad-message", () => {
    expect(parseLinkMessage('{"type":"sync.unknown"}')).toEqual({ ok: false, code: "bad-message" });
  });

  it("unknown extra fields are stripped, not rejected", () => {
    const result = parseLinkMessage('{"type":"ping","sentMs":5,"newField":{"x":1}}');
    expect(result).toEqual({ ok: true, message: { type: "ping", sentMs: 5 } });
  });

  it("an integer beyond 2^53 - 1 is rejected", () => {
    expect(parseLinkMessage('{"type":"ping","sentMs":9007199254740992}').ok).toBe(false);
  });
});

describe("field rules", () => {
  it("revisions: time must be within the protocol range and the device id valid", () => {
    expect(linkMessageSchema.safeParse(docsWith({ body: BODY, rev: { t: 4102444800001, d: REV.d } })).success).toBe(false);
    expect(linkMessageSchema.safeParse(docsWith({ body: BODY, rev: { t: 4102444800000, d: REV.d } })).success).toBe(true);
    expect(linkMessageSchema.safeParse(docsWith({ body: BODY, rev: { t: 1, d: "" } })).success).toBe(false);
  });

  it("hello needs a headset device id and challenge a PC one", () => {
    expect(linkMessageSchema.safeParse({ ...example(1), deviceId: "pc_0011223344556677" }).success).toBe(false);
    expect(linkMessageSchema.safeParse({ ...example(2), pcId: "hs_0011223344556677" }).success).toBe(false);
  });

  it("nonces and proofs must be base64url of the stated length", () => {
    expect(linkMessageSchema.safeParse({ ...example(1), nonce: "A".repeat(42) }).success).toBe(false);
    expect(linkMessageSchema.safeParse({ ...example(1), nonce: "A".repeat(43) + "=" }).success).toBe(false);
    expect(linkMessageSchema.safeParse({ ...example(3), proof: "A".repeat(44) }).success).toBe(false);
    expect(linkMessageSchema.safeParse({ ...example(2), codeSalt: "A".repeat(21) }).success).toBe(false);
  });

  it("hello's display texts are at most 40 characters", () => {
    expect(linkMessageSchema.safeParse({ ...example(1), deviceName: "x".repeat(40) }).success).toBe(true);
    expect(linkMessageSchema.safeParse({ ...example(1), deviceName: "x".repeat(41) }).success).toBe(false);
  });

  it("welcome takes 1 to 4 plain dotted IPv4 addresses", () => {
    const welcome = (addresses: string[]) => linkMessageSchema.safeParse({ ...example(4), addresses });
    expect(welcome(["192.168.1.20"]).success).toBe(true);
    expect(welcome([]).success).toBe(false);
    expect(welcome(["1.1.1.1", "1.1.1.2", "1.1.1.3", "1.1.1.4", "1.1.1.5"]).success).toBe(false);
    expect(welcome(["10.1"]).success).toBe(false);
    expect(welcome(["010.0.0.1"]).success).toBe(false);
    expect(welcome(["256.0.0.1"]).success).toBe(false);
  });

  it("the port is 1 to 65535", () => {
    expect(linkMessageSchema.safeParse({ ...example(4), port: 0 }).success).toBe(false);
    expect(linkMessageSchema.safeParse({ ...example(4), port: 65536 }).success).toBe(false);
  });

  it("sequence numbers start at 1", () => {
    expect(linkMessageSchema.safeParse({ ...example(11), seq: 0 }).success).toBe(false);
  });

  it("an enum outside the contract is rejected", () => {
    expect(linkMessageSchema.safeParse({ ...example(1), mode: "pair-nfc" }).success).toBe(false);
    expect(linkMessageSchema.safeParse({ ...example(14), code: "not-a-code" }).success).toBe(false);
    expect(linkMessageSchema.safeParse({ ...example(10), docs: [{ ...rejectDoc(), code: "nope" }] }).success).toBe(false);
  });

  it("sync.reject messages are at most 200 characters", () => {
    const reject = (message: string) => linkMessageSchema.safeParse({ ...example(10), docs: [{ ...rejectDoc(), message }] });
    expect(reject("x".repeat(200)).success).toBe(true);
    expect(reject("x".repeat(201)).success).toBe(false);
  });

  it("pictures.want takes at most 200 safe scan ids", () => {
    const want = (ids: string[]) => linkMessageSchema.safeParse({ type: "pictures.want", ids });
    expect(want(Array.from({ length: 200 }, (_, i) => `s${i}`)).success).toBe(true);
    expect(want(Array.from({ length: 201 }, (_, i) => `s${i}`)).success).toBe(false);
    expect(want(["../etc"]).success).toBe(false);
  });

  it("the sync.docs id is not checked here: a bad document is rejected per entry, not per message", () => {
    expect(linkMessageSchema.safeParse(docsWith({ body: BODY, id: "widget/x" })).success).toBe(true);
  });
});

describe("error codes and close codes", () => {
  it.each(CLOSE_TABLE)("%s ends with its section 4.5 close code", (code, close) => {
    expect(ERROR_CLOSE_CODES[code as (typeof ERROR_CODES)[number]]).toBe(close);
  });

  it("every error code of the contract has a close code, and the close codes are the contract's", () => {
    expect(Object.keys(ERROR_CLOSE_CODES).sort()).toEqual([...ERROR_CODES].sort());
    for (const close of Object.values(ERROR_CLOSE_CODES)) {
      expect(Object.values(CLOSE_CODES)).toContain(close);
    }
  });

  it("every reject code of the contract is accepted in sync.reject", () => {
    for (const code of REJECT_CODES) {
      const message = { ...example(10), docs: [{ ...rejectDoc(), code }] };
      expect(linkMessageSchema.safeParse(message).success, code).toBe(true);
    }
  });
});

describe("the union", () => {
  it("covers exactly the message types of the contract", () => {
    const covered = linkMessageSchema.options.map((option) => {
      const values = (option.shape.type as unknown as { values: Set<string> }).values;
      return [...values];
    });
    expect(covered.flat().sort()).toEqual([...MESSAGE_TYPES].sort());
    expect(covered.every((values) => values.length === 1)).toBe(true);
  });

  it("an unknown type is an error on the type field, a known type is not", () => {
    const unknown = linkMessageSchema.safeParse({ type: "sync.nothing" });
    expect(unknown.success).toBe(false);
    for (const type of MESSAGE_TYPES) {
      const result = linkMessageSchema.safeParse({ type });
      const typeIssues = result.success ? [] : result.error.issues.filter((issue) => issue.path[0] === "type");
      expect(typeIssues, type).toHaveLength(0);
    }
  });
});

describe("phone message vectors", () => {
  const cases = handshake.phoneMessages as { name: string; message: Record<string, unknown>; ok: boolean }[];

  it.each(cases)("$name", ({ message, ok }) => {
    const parsed = parseLinkMessage(JSON.stringify(message));
    expect(parsed.ok).toBe(ok);
    if (!parsed.ok) return;
    const present = Object.fromEntries(Object.entries(message).filter(([, value]) => value !== null));
    expect(parsed.message).toEqual(present);
  });
});

describe("null fields", () => {
  it("are absent at the top level of any message", () => {
    const message = { ...example(14), attemptsLeft: null, protocolMin: null };
    expect(parseLinkMessage(JSON.stringify(message)).ok).toBe(true);
  });

  it("are left alone inside a document body", () => {
    const body = { id: "bench", name: null };
    const parsed = parseLinkMessage(JSON.stringify(docsWith({ body })));
    expect(parsed.ok && parsed.message.type === "sync.docs" && parsed.message.docs[0]?.body).toEqual(body);
  });
});

describe("isIgnorableMessage", () => {
  it("is true for an unknown type and a sensor message", () => {
    expect(isIgnorableMessage({ type: "sync.unknown" })).toBe(true);
    expect(isIgnorableMessage({ type: "sensors.data", v: 9 })).toBe(true);
  });

  it("is false for a malformed known message and for what is no message", () => {
    for (const value of [{ type: "ping" }, null, 5, "sensors.data", [], {}, { type: 1 }]) {
      expect(isIgnorableMessage(value), JSON.stringify(value)).toBe(false);
    }
  });
});
