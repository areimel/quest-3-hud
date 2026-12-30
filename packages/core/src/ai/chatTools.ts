// Every operation the chat surface offers, as a tool, by one adapter.
import { jsonSchema, tool } from "ai";
import type { ToolSet } from "ai";

import { StateChangedError } from "../ops/confirmation.ts";
import type { Confirmation } from "../ops/confirmation.ts";
import type { OpContext, ToolStopReason } from "../ops/context.ts";
import { OpError } from "../ops/errors.ts";
import { confirm, describeOps, invoke, opsFor } from "../ops/registry.ts";
import type { InvokeResult } from "../ops/registry.ts";
import type { Op, OpDescription, Surface } from "../ops/types.ts";

/** The part of the registry the assistant uses; tests pass a fake. */
export interface ToolRegistry {
  opsFor(surface: Surface): Op[];
  describeOps(): OpDescription[];
  invoke(ctx: OpContext, name: string, input: unknown): Promise<InvokeResult>;
  confirm(ctx: OpContext, name: string, input: unknown): Promise<Confirmation>;
}

export const appRegistry: ToolRegistry = { opsFor, describeOps, invoke, confirm };

export type Answer = "allowed" | "refused" | "timedOut" | "stopped";

export interface ToolCallHooks {
  /** Asks the person about a destructive call. */
  confirm(toolCallId: string, name: string, input: unknown, asked: Confirmation): Promise<Answer>;
  stopped(): boolean;
  /** Notes a call and its outcome for the saved message and the events. */
  called(toolCallId: string, name: string, input: unknown): void;
  finished(toolCallId: string, ok: boolean, result: unknown, reason?: ToolStopReason): void;
}

type ToolOutcome = { ok: true; result: unknown } | { ok: false; error: string };
type Ran = { outcome: ToolOutcome; reason?: ToolStopReason };

const notRun: Record<Exclude<Answer, "allowed">, string> = {
  refused: "Refused: the user did not allow this. Do not try it again.",
  timedOut: "Refused: the user did not answer in time. Do not try it again.",
  stopped: "Stopped by the user.",
};

const skipped = (reason: keyof typeof notRun): Ran => ({
  outcome: { ok: false, error: notRun[reason] },
  reason,
});

export function registryTools(
  registry: ToolRegistry,
  ctx: OpContext,
  hooks: ToolCallHooks,
): ToolSet {
  const offered = new Set(registry.opsFor("chat").map((op) => op.name));

  async function run(op: OpDescription, toolCallId: string, input: unknown): Promise<Ran> {
    try {
      let context = ctx;
      let approvedInput = input;
      if (op.destructive) {
        const asked = await registry.confirm(ctx, op.name, input);
        const answer = await hooks.confirm(toolCallId, op.name, input, asked);
        if (answer !== "allowed") return skipped(answer);
        context = { ...ctx, approved: asked.fingerprint };
        approvedInput = asked.input;
      }
      if (hooks.stopped()) return skipped("stopped");
      const { output } = await registry.invoke(context, op.name, approvedInput);
      return { outcome: { ok: true, result: output } };
    } catch (error) {
      // invoke and confirm throw only OpError, whose messages are written to be read.
      const message = error instanceof OpError ? error.message : "The operation failed.";
      const outcome = { ok: false as const, error: message };
      return error instanceof StateChangedError ? { outcome, reason: "changed" } : { outcome };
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
            const { outcome, reason } = await run(op, toolCallId, input);
            const shown = outcome.ok ? outcome.result : outcome.error;
            hooks.finished(toolCallId, outcome.ok, shown, reason);
            return outcome;
          },
        }),
      ]),
  );
}
