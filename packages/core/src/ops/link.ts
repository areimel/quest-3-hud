// State of the link to the headset and its port.
import { z } from "zod";
import type { ServerLinkStatus } from "../link/control.ts";
import type { OpContext } from "./context.ts";
import { headsetSchema } from "./pair.ts";
import { defineOp, defineOps } from "./types.ts";

const linkStatusSchema = z.object({
  connected: z.boolean().describe("Whether the headset is connected now"),
  headset: headsetSchema,
  port: z.number().describe("The port the headset connects to"),
  lastSyncMs: z.number().nullable().describe("When the two last synced, in Unix milliseconds"),
  rejected: z
    .array(
      z.object({
        id: z.string().describe("The document's id"),
        code: z.string().describe("Why, as a protocol code"),
        message: z.string().describe("Why, in words"),
      }),
    )
    .describe("Documents the headset refused to apply"),
  problem: z.string().optional().describe("Why the headset cannot connect"),
});

const status = async (ctx: OpContext) => {
  const current: ServerLinkStatus = await ctx.link.status();
  return {
    ...current,
    rejected: current.rejected.map(({ id, code, message }) => ({ id, code, message })),
  };
};

export const linkOps = defineOps(
  defineOp({
    name: "link.status",
    summary: "Show whether the headset is connected, when it last synced and what it refused.",
    input: z.object({}),
    output: linkStatusSchema,
    mutates: false,
    destructive: false,
    run: status,
  }),

  defineOp({
    name: "link.disconnect",
    summary: "Close the present link to the headset, which may then connect again.",
    input: z.object({}),
    output: linkStatusSchema,
    mutates: true,
    destructive: false,
    slow: true,
    async run(ctx) {
      await ctx.link.disconnect();
      return status(ctx);
    },
  }),

  defineOp({
    name: "link.setPort",
    summary: "Change the port the headset connects to; the headset must then pair again.",
    input: z.object({
      port: z.int().min(1).max(65535).describe("The new port, 1 to 65535"),
    }),
    output: linkStatusSchema,
    mutates: true,
    destructive: false,
    slow: true,
    async run(ctx, { port }) {
      await ctx.link.setPort(port);
      return status(ctx);
    },
  }),
);
