// The socket wire format: one JSON frame per line. Both ends validate everything they receive.
import { z } from "zod";
import { opErrorCodes } from "../ops/errors.ts";

/** Change when a frame changes in a way the other side cannot read. */
export const protocolVersion = 2;

/** Scan pictures travel as file paths, so no real frame comes near this. */
export const maxFrameBytes = 4 * 1024 * 1024;

const id = z.number().int().nonnegative();
const errorShape = z.object({ code: z.enum(opErrorCodes), message: z.string() });
const hello = z.object({ type: z.literal("hello"), protocol: z.number().int() });
/**
 * A host says `cancel` when it reads cancel frames. One that does not would drop the connection
 * on one, so a client sends none to it. Not a new protocol version: both ways stay readable.
 */
const hostHello = hello.extend({ cancel: z.boolean().optional() });

export const clientFrame = z.discriminatedUnion("type", [
  hello,
  z.object({ type: z.literal("invoke"), id, name: z.string(), input: z.unknown().optional() }),
  z.object({ type: z.literal("describe"), id }),
  /** Asks a host that cannot encrypt to close, so that the sender can host instead. */
  z.object({ type: z.literal("handover"), id }),
  /** The caller of the invoke with this id stopped waiting for it. It is not answered. */
  z.object({ type: z.literal("cancel"), id }),
]);

const opEvent = z.discriminatedUnion("type", [
  z.object({ type: z.literal("chat.delta"), threadId: z.string(), text: z.string() }),
  z.object({
    type: z.literal("chat.toolCall"),
    threadId: z.string(),
    toolCallId: z.string(),
    name: z.string(),
    input: z.unknown().optional(),
  }),
  z.object({
    type: z.literal("chat.confirm"),
    threadId: z.string(),
    toolCallId: z.string(),
    name: z.string(),
    input: z.unknown().optional(),
    target: z.string(),
    fingerprint: z.string(),
  }),
  z.object({
    type: z.literal("chat.toolResult"),
    threadId: z.string(),
    toolCallId: z.string(),
    ok: z.boolean(),
    result: z.unknown().optional(),
    reason: z.enum(["refused", "timedOut", "changed", "stopped"]).optional(),
  }),
]);

export const serverFrame = z.discriminatedUnion("type", [
  hostHello,
  z.object({ type: z.literal("result"), id, ok: z.literal(true), value: z.unknown() }),
  z.object({ type: z.literal("failure"), id, error: errorShape }),
  z.object({ type: z.literal("event"), id, event: opEvent }),
  z.object({
    type: z.literal("change"),
    change: z.object({ ids: z.array(z.string()), origin: z.enum(["local", "remote"]) }),
  }),
  z.object({ type: z.literal("mutation"), name: z.string() }),
  z.object({
    type: z.literal("link"),
    status: z.looseObject({
      connected: z.boolean(),
      port: z.number(),
      lastSyncMs: z.number().nullable(),
      rejected: z.array(z.unknown()),
    }),
  }),
  /** The connection is being closed, and why. */
  z.object({ type: z.literal("fatal"), error: errorShape }),
]);

export const invokeValue = z.object({ output: z.unknown(), mutated: z.boolean() });

export const handoverValue = z.object({ accepted: z.boolean() });

export const describeValue = z.array(
  z.looseObject({ name: z.string(), toolName: z.string(), surfaces: z.array(z.string()) }),
);

export type ClientFrame = z.output<typeof clientFrame>;
export type ServerFrame = z.input<typeof serverFrame>;

/** The line to write, or null when it would be over the limit. */
export function encodeFrame(frame: object): string | null {
  const line = `${JSON.stringify(frame)}\n`;
  return Buffer.byteLength(line) > maxFrameBytes ? null : line;
}

/**
 * Splits a byte stream into validated frames. Calls `onBad` once, then ignores the rest, on a
 * frame that is too large, not JSON or not of the schema.
 */
export function createFrameReader<S extends z.ZodType>(
  schema: S,
  onFrame: (frame: z.output<S>) => void,
  onBad: (reason: string) => void,
): (chunk: Buffer) => void {
  let parts: Buffer[] = [];
  let length = 0;
  let dead = false;

  const fail = (reason: string) => {
    dead = true;
    parts = [];
    onBad(reason);
  };

  const take = (line: Buffer) => {
    let json: unknown;
    try {
      json = JSON.parse(line.toString("utf8"));
    } catch {
      return fail("A frame was not JSON.");
    }
    const frame = schema.safeParse(json);
    if (!frame.success) return fail("A frame did not fit the protocol.");
    onFrame(frame.data);
  };

  return (chunk) => {
    let rest = chunk;
    while (!dead) {
      const end = rest.indexOf(10);
      const piece = end < 0 ? rest : rest.subarray(0, end);
      length += piece.length;
      if (length >= maxFrameBytes) return fail("A frame was too large.");
      parts.push(piece);
      if (end < 0) return;
      const line = Buffer.concat(parts);
      parts = [];
      length = 0;
      rest = rest.subarray(end + 1);
      take(line);
    }
  };
}
