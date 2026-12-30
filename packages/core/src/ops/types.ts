// The shape of an operation. Safe for the renderer: no Node imports here.
import type { z } from "zod";
import type { Confirmation } from "./confirmation.ts";
import type { OpContext } from "./context.ts";

export type Surface = "desktop" | "cli" | "mcp" | "chat";

export const surfaces: readonly Surface[] = ["desktop", "cli", "mcp", "chat"];

export interface OpSpec<
  N extends string,
  I extends z.ZodObject,
  O extends z.ZodObject,
> {
  /** `group.verb`. */
  name: N;
  /** One sentence, for a person and for a model choosing a tool. */
  summary: string;
  /** Every field needs `.describe()`. Unknown fields are rejected. */
  input: I;
  output: O;
  mutates: boolean;
  /** Loses data; the chat assistant asks before running it. */
  destructive: boolean;
  /**
   * Waits on the network, so it runs outside the store lock. If it saves, it must read the
   * document again after the wait, inside `withStoreLock`.
   */
  slow?: boolean;
  /** Sends `OpEvent`s through `ctx.emit` before resolving. Implies `slow`. */
  streams?: boolean;
  run(ctx: OpContext, input: z.output<I>): Promise<z.input<O>> | z.input<O>;
  /**
   * Required when `destructive`: describes what `run` would destroy for this input, resolved the
   * way `run` resolves it, changing nothing. Must not take the store lock.
   */
  confirm?(
    ctx: OpContext,
    input: z.output<I>,
  ): Promise<Confirmation<z.output<I>>> | Confirmation<z.output<I>>;
}

export type Op<
  N extends string = string,
  I extends z.ZodObject = z.ZodObject,
  O extends z.ZodObject = z.ZodObject,
> = Readonly<OpSpec<N, I, O>>;

export function defineOp<
  const N extends `${string}.${string}`,
  I extends z.ZodObject,
  O extends z.ZodObject,
>(spec: OpSpec<N, I, O>): Op<N, I, O> {
  // strict() keeps the field types and any refinements; a misspelt field becomes an error.
  return { ...spec, input: spec.input.strict() as unknown as I };
}

/** A group's operations. Keeps each name and schema in the type, for `OpInput` and `OpOutput`. */
export function defineOps<const T extends readonly Op[]>(...ops: T): T {
  return ops;
}

export type JsonSchema = Record<string, unknown>;

/** What the generators and the renderer get: plain JSON. */
export interface OpDescription {
  name: string;
  group: string;
  verb: string;
  /** For MCP and AI tools, which do not allow dots: `notes_addLine`. */
  toolName: string;
  summary: string;
  inputSchema: JsonSchema;
  outputSchema: JsonSchema;
  mutates: boolean;
  destructive: boolean;
  streams: boolean;
  /** The surfaces that offer this operation. */
  surfaces: Surface[];
}
