// Pairing offers and forgetting the headset (protocol 3). Outside the store lock (`slow`):
// they change the link, not documents, and closing a link must not wait on the sync engine.
import { z } from "zod";
import { confirmation } from "./confirmation.ts";
import type { OpContext } from "./context.ts";
import { defineOp, defineOps } from "./types.ts";

export const headsetSchema = z
  .object({
    deviceId: z.string().describe("The headset's id"),
    name: z.string().describe("The headset's name"),
  })
  .nullable()
  .describe("The paired headset, or null");

const pairStatusSchema = z.object({
  offer: z
    .enum(["none", "open", "expired", "locked", "used"])
    .describe("The pairing offer; locked means only the QR code still works"),
  expiresAtMs: z.number().nullable().describe("When the offer ends, in Unix milliseconds"),
  headset: headsetSchema,
});

const status = (ctx: OpContext) => ctx.link.pairingStatus();

export const pairOps = defineOps(
  defineOp({
    name: "pair.start",
    summary: "Open a pairing offer for the headset: a QR code and a typed code, for 5 minutes.",
    input: z.object({}),
    output: z.object({
      uri: z.string().describe("The text to draw as a QR code; secret"),
      addresses: z.array(z.string()).describe("This computer's addresses, best first"),
      port: z.number().describe("The port the headset connects to"),
      code: z.string().describe("The code to type on the headset instead; secret"),
      expiresAtMs: z.number().describe("When the offer ends, in Unix milliseconds"),
    }),
    mutates: true,
    destructive: false,
    slow: true,
    run: (ctx) => ctx.link.startPairing(),
  }),

  defineOp({
    name: "pair.status",
    summary: "Show whether a pairing offer is open and which headset is paired.",
    input: z.object({}),
    output: pairStatusSchema,
    mutates: false,
    destructive: false,
    run: status,
  }),

  defineOp({
    name: "pair.cancel",
    summary: "End the open pairing offer.",
    input: z.object({}),
    output: pairStatusSchema,
    mutates: true,
    destructive: false,
    slow: true,
    async run(ctx) {
      await ctx.link.cancelPairing();
      return status(ctx);
    },
  }),

  defineOp({
    name: "pair.forget",
    summary: "Forget the paired headset; its keys stop working and documents stay.",
    input: z.object({}),
    output: pairStatusSchema,
    mutates: true,
    destructive: true,
    slow: true,
    async confirm(ctx, input) {
      const { headset } = await ctx.link.pairingStatus();
      const target = headset
        ? `the headset "${headset.name}" (${headset.deviceId})`
        : "no headset is paired";
      return confirmation(target, input, headset?.deviceId ?? null);
    },
    async run(ctx) {
      await ctx.link.forget();
      return status(ctx);
    },
  }),
);
