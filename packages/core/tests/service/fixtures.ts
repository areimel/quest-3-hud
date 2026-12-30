import { mkdtempSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";

import { z } from "zod";

import { OpError } from "../../src/ops/errors.ts";
import { createRegistry } from "../../src/ops/registry.ts";
import { createTestContext } from "../../src/ops/testing.ts";
import { defineOp, defineOps } from "../../src/ops/types.ts";
import type { CreateContext } from "../../src/service/host.ts";
import { resolvePaths } from "../../src/service/paths.ts";

const ops = defineOps(
  defineOp({
    name: "fake.echo",
    summary: "Returns the text.",
    input: z.object({ text: z.string().describe("Any text") }),
    output: z.object({ text: z.string() }),
    mutates: false,
    destructive: false,
    run: (_ctx, input) => ({ text: input.text }),
  }),
  defineOp({
    name: "fake.write",
    summary: "Saves notes.",
    input: z.object({ text: z.string().describe("Any text") }),
    output: z.object({}),
    mutates: true,
    destructive: false,
    async run(ctx, input) {
      await ctx.store.commit([{ id: "notes/a", body: { text: input.text } }]);
      return {};
    },
  }),
  defineOp({
    name: "fake.refuse",
    summary: "Always refuses.",
    input: z.object({}),
    output: z.object({}),
    mutates: false,
    destructive: false,
    run() {
      throw new OpError("refused", "Not allowed here.");
    },
  }),
  defineOp({
    name: "fake.stream",
    summary: "Sends three events.",
    input: z.object({}),
    output: z.object({ done: z.boolean() }),
    mutates: false,
    destructive: false,
    streams: true,
    async run(ctx) {
      for (const text of ["a", "b", "c"]) {
        ctx.emit({ type: "chat.delta", threadId: "t", text });
        await new Promise((resolve) => setTimeout(resolve, 5));
      }
      return { done: true };
    },
  }),
  defineOp({
    name: "fake.hang",
    summary: "Never finishes.",
    input: z.object({}),
    output: z.object({}),
    mutates: false,
    destructive: false,
    slow: true,
    run: () => new Promise<never>(() => {}),
  }),
);

export const registry = createRegistry(ops, []);

export const createContext: CreateContext = ({ paths }) => {
  const context = createTestContext();
  context.paths = paths;
  return { context, dispose: () => {} };
};

export function tempHome() {
  const home = mkdtempSync(join(tmpdir(), "hud-"));
  const paths = resolvePaths({
    env: { HUD_HOME: home },
    platform: "linux",
    home,
    tmp: home,
    uid: process.getuid!(),
  });
  return { home, paths, remove: () => rmSync(home, { recursive: true, force: true }) };
}
