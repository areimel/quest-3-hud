import { describe, expect, it } from "vitest";

import { demoOps } from "./testOps.ts";
import { fakeIo, fakeService, hud } from "./helpers.ts";

async function received(args: string[], io = fakeIo()) {
  const service = fakeService({ ops: demoOps });
  const result = await hud(["demo", "all-shapes", ...args, "--json"], service, io);
  return { ...result, input: service.calls[0]?.input };
}

describe("flags", () => {
  it("builds the input from every shape of flag", async () => {
    const { code, input } = await received([
      "--name", "x", "--count", "-3", "--ratio", "0.5", "--enabled", "--no-defaulted",
      "--colour", "red", "--tags", "a,b\\,c", "--tags", "d", "--sizes", "1,2", "--picks", "a,b",
      "--points-json", '[{"x":1}]', "--nested-json", '{"deep":"y"}',
      "--extra-json", '{"k":"v"}', "--duration", "25:00", "--json-value", "z",
    ]);
    expect(code).toBe(0);
    expect(input).toEqual({
      name: "x", count: -3, ratio: 0.5, enabled: true, defaulted: false, colour: "red",
      tags: ["a", "b,c", "d"], sizes: [1, 2], picks: ["a", "b"], points: [{ x: 1 }],
      nested: { deep: "y" }, extra: { k: "v" }, duration: "25:00", json: "z",
    });
  });

  it("sends only what was set, with a numeric duration as a number", async () => {
    expect((await received(["--name", "x", "--duration", "90"])).input).toEqual({
      name: "x",
      duration: 90,
    });
    expect((await received(["--name", "x", "--tags", ""])).input).toEqual({ name: "x", tags: [] });
  });

  it.each([
    ["--count", "1.5"],
    ["--ratio", "lots"],
    ["--colour", "blue"],
    ["--picks", "c"],
    ["--nested-json", "{"],
    ["--unknown", "1"],
  ])("rejects %s %s as usage", async (flag, value) => {
    const { code, out, input } = await received(["--name", "x", flag, value]);
    expect(code).toBe(2);
    expect(JSON.parse(out).error.code).toBe("invalid");
    expect(input).toBeUndefined();
  });

  it("shows descriptions, choices and required fields in help", async () => {
    const { code, out } = await received(["--help"]);
    expect(code).toBe(0);
    const help = out.replace(/\s+/g, " ");
    expect(help).toContain("A text (required)");
    expect(help).toContain('choices: "red", "green"');
    expect(help).toContain("--no-enabled");
    expect(help).not.toContain("--secret-word");
  });

  it("takes --input as text or from stdin, with flags on top", async () => {
    expect((await received(["--input", '{"name":"a","count":1}', "--count", "2"])).input).toEqual({
      name: "a",
      count: 2,
    });
    const io = fakeIo({ stdin: '{"name":"from stdin","secretWord":"s3"}' });
    expect((await received(["--input", "-"], io)).input).toEqual({
      name: "from stdin",
      secretWord: "s3",
    });
    for (const bad of ["[1]", "{nope"]) expect((await received(["--input", bad])).code).toBe(2);
  });
});
