import { describe, expect, it } from "vitest";
import { nextPhoneOffset, servesDocument } from "../src/link/phone.ts";
import vectors from "../vectors/revisions.json" with { type: "json" };

interface ServedCase {
  name: string;
  docKinds: string[] | null;
  ids: string[];
  served: string[];
}

interface ClockCase {
  name: string;
  pings: { nowMs: number; linkMs?: number }[];
  offsets: number[];
}

describe("served kinds vectors", () => {
  it.each(vectors.servedKinds as ServedCase[])("$name", ({ docKinds, ids, served }) => {
    expect(ids.filter((id) => servesDocument(docKinds ?? undefined, id))).toEqual(served);
  });

  it("does not serve an id that does not parse when a list is given", () => {
    expect(servesDocument(["notes"], "chat/1")).toBe(false);
    expect(servesDocument(undefined, "chat/1")).toBe(true);
  });
});

describe("phone clock vectors", () => {
  it.each(vectors.phoneClock as ClockCase[])("$name", ({ pings, offsets }) => {
    let state = { offsetMs: 0, hadLinkMs: false };
    const seen = pings.map((ping) => (state = nextPhoneOffset(state, ping)).offsetMs);
    expect(seen).toEqual(offsets);
  });
});
