// Every operation the chat surface offers, as a tool, by one adapter.
import { jsonSchema, tool } from "ai";
import type { ToolSet } from "ai";

import type { OpContext } from "../ops/context.ts";
import { OpError } from "../ops/errors.ts";
import { describeOps, invoke, opsFor } from "../ops/registry.ts";
import type { InvokeResult } from "../ops/registry.ts";
import type { Op, OpDescription, Surface } from "../ops/types.ts";

/** The part of the registry the assistant uses; tests pass a fake. */
export interface ToolRegistry {
  opsFor(surface: Surface): Op[];
  describeOps(): OpDescription[];
  invoke(ctx: OpContext, name: string, input: unknown): Promise<InvokeResult>;
}

export const appRegistry: ToolRegistry = { opsFor, describeOps, invoke };

export interface ToolCallHooks {
  /** Resolves true when the person allows a destructive call. */
  confirm(toolCallId: string, name: string, input: unknown): Promise<boolean>;
  stopped(): boolean;
  /** Notes a call and its outcome for the saved message and the events. */
  called(toolCallId: string, name: string, input: unknown): void;
  finished(toolCallId: string, ok: boolean, result: unknown): void;
}

type ToolOutcome = { ok: true; result: unknown } | { ok: false; error: string };

export function registryTools(
  registry: ToolRegistry,
  ctx: OpContext,
  hooks: ToolCallHooks,
): ToolSet {
  const offered = new Set(registry.opsFor("chat").map((op) => op.name));

  async function run(op: OpDescription, toolCallId: string, input: unknown): Promise<ToolOutcome> {
    if (op.destructive && !(await hooks.confirm(toolCallId, op.name, input))) {
      return { ok: false, error: "Refused: the user did not allow this. Do not try it again." };
    }
    if (hooks.stopped()) return { ok: false, error: "Stopped by the user." };
    try {
      return { ok: true, result: (await registry.invoke(ctx, op.name, input)).output };
    } catch (error) {
      // invoke throws only OpError, whose messages are written to be read.
      const message = error instanceof OpError ? error.message : "The operation failed.";
      return { ok: false, error: message };
    }
  }

  return Object.fromEntries(
    registry
      .describeOps()
      .filter((op) => offered.has(op.name))
      .map((op) => [
        op.toolName,
        tool({
          description: op.summary,
          // invoke validates the input against the operation's own schema.
          inputSchema: jsonSchema<Record<string, unknown>>(op.inputSchema),
          async execute(input, { toolCallId }) {
            hooks.called(toolCallId, op.name, input);
            const outcome = await run(op, toolCallId, input);
            hooks.finished(toolCallId, outcome.ok, outcome.ok ? outcome.result : outcome.error);
            return outcome;
          },
        }),
      ]),
  );
}
