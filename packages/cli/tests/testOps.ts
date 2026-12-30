// Made-up operations with every input shape, to test what is generated from a schema.
import { defineOp, defineOps } from "@quest3hud/core/ops/types";
import { z } from "zod";

const shapes = defineOp({
  name: "demo.allShapes",
  summary: "Take one of everything.",
  input: z.object({
    name: z.string().describe("A text"),
    count: z.number().int().optional().describe("A whole number"),
    ratio: z.number().optional().describe("A number"),
    enabled: z.boolean().optional().describe("A switch"),
    defaulted: z.boolean().default(false).describe("A switch with a default"),
    colour: z.enum(["red", "green"]).optional().describe("A choice"),
    tags: z.array(z.string()).optional().describe("Texts"),
    sizes: z.array(z.number()).optional().describe("Numbers"),
    picks: z.array(z.enum(["a", "b"])).optional().describe("Choices"),
    points: z.array(z.object({ x: z.number().describe("x") })).optional().describe("Objects"),
    nested: z.object({ deep: z.string().describe("Inner") }).optional().describe("An object"),
    extra: z.record(z.string(), z.string()).optional().describe("A map"),
    duration: z.union([z.number(), z.string()]).optional().describe("Seconds or text"),
    json: z.string().optional().describe("Clashes with a flag of the command line"),
    secretWord: z.string().optional().describe("The secret word").meta({ writeOnly: true }),
  }),
  output: z.object({ received: z.record(z.string(), z.unknown()) }),
  mutates: false,
  destructive: false,
  run: (_ctx, input) => ({ received: input }),
});

const wipe = defineOp({
  name: "demo.wipe",
  summary: "Lose everything.",
  input: z.object({}),
  output: z.object({ ok: z.boolean() }),
  mutates: true,
  destructive: true,
  confirm: (_ctx, input) => ({ target: "everything", fingerprint: "all", input }),
  run: () => ({ ok: true }),
});

export const demoOps = defineOps(shapes, wipe);
