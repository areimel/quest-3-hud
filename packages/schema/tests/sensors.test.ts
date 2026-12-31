import { describe, expect, it } from "vitest";
import { sensorFields } from "../src/contract.ts";
import { encodeLinkMessage, parseLinkMessage } from "../src/link/messages.ts";
import vectors from "../vectors/sensors.json" with { type: "json" };

interface Vectors {
  valid: { name: string; message: unknown; expected: unknown }[];
  invalid: { name: string; message: unknown }[];
}

const read = (message: unknown) => parseLinkMessage(JSON.stringify(message));

describe.each(["sub", "data", "align"] as const)("sensors.%s vectors", (kind) => {
  const { valid, invalid } = vectors[kind] as Vectors;

  it.each(valid)("reads $name", ({ message, expected }) => {
    const parsed = read(message);
    expect(parsed).toEqual({ ok: true, message: expected });
    if (parsed.ok) expect(JSON.parse(encodeLinkMessage(parsed.message))).toEqual(expected);
  });

  it.each(invalid)("refuses $name", ({ message }) => {
    expect(read(message)).toEqual({ ok: false, code: "bad-message" });
  });
});

describe("sensor field ranges", () => {
  type Field = { type: string; max?: number };
  const bounded = Object.entries(sensorFields as Record<string, Record<string, Field>>).flatMap(([group, fields]) =>
    Object.entries(fields).flatMap(([name, { max }]) => (max === undefined ? [] : [{ group, name, max }])),
  );

  it.each(bounded)("$group.$name stops at $max", ({ group, name, max }) => {
    const data = (value: number) => {
      const position = group === "location" ? { lat: 0, lon: 0 } : {};
      return { type: "sensors.data", v: 1, atMs: 0, [group]: { ...position, [name]: value } };
    };
    expect(read(data(max)).ok).toBe(true);
    expect(read(data(max + 1)).ok).toBe(false);
  });

  it("drops a generation that has no mobile network", () => {
    const data = { type: "sensors.data", v: 1, atMs: 0, signal: { network: "wifi", generation: "5g" } };
    expect(read(data)).toEqual({ ok: true, message: { ...data, signal: { network: "wifi" } } });
  });
});
