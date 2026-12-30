import { createTestContext } from "@quest3hud/core/ops/testing";
import { describe, expect, it } from "vitest";

import { fakeIo, fakeService, hud } from "./helpers.ts";

const KEY = "sk-test-0123456789";
const setKey = ["ai", "set-key", "--provider", "anthropic"];

async function run(args: string[], io = fakeIo()) {
  const context = createTestContext();
  const stored: string[] = [];
  context.secrets.set = async (_name, value) => void stored.push(value);
  const result = await hud(args, fakeService({ context }), io);
  return { ...result, stored, printed: result.out + result.err };
}

describe("secrets", () => {
  it("reads the key from a hidden prompt on a terminal", async () => {
    const result = await run(setKey, fakeIo({ tty: true, secret: KEY }));
    expect(result.code).toBe(0);
    expect(result.stored).toEqual([KEY]);
    expect(result.io.secretQuestions).toHaveLength(1);
    expect(result.printed).not.toContain(KEY);
  });

  it("reads the key from stdin without a terminal, alone or inside --input -", async () => {
    expect((await run(setKey, fakeIo({ stdin: `${KEY}\n` }))).stored).toEqual([KEY]);
    const stdin = JSON.stringify({ provider: "openai", key: KEY });
    const result = await run(["ai", "set-key", "--input", "-"], fakeIo({ stdin }));
    expect(result.stored).toEqual([KEY]);
    expect(result.printed).not.toContain(KEY);
  });

  it.each([
    [...setKey, "--key", KEY],
    [...setKey, `--key=${KEY}`],
    [...setKey, KEY],
    ["ai", "setKey", "--provider", KEY],
    [...setKey, "--input", JSON.stringify({ key: KEY })],
    [...setKey, "--input", `{"key":"${KEY}`],
    [...setKey, "--key", KEY, "--json"],
  ])("refuses a key given as an argument without repeating it: %j", async (...args) => {
    const result = await run(args);
    expect(result.code).toBe(2);
    expect(result.stored).toEqual([]);
    expect(result.printed).not.toContain(KEY);
  });

  it("keeps the key out of an error that quotes it", async () => {
    const context = createTestContext();
    const { OpError } = await import("@quest3hud/core/ops/errors");
    context.secrets.set = async (_name, value) => {
      throw new OpError("unauthorized", `Bad key ${value}`);
    };
    const result = await hud(setKey, fakeService({ context }), fakeIo({ stdin: KEY }));
    expect(result.code).toBe(7);
    expect(result.err).toContain("Bad key ***");
    expect(result.err).not.toContain(KEY);
  });
});
