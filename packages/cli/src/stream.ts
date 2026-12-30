// Shows a streaming operation's progress and answers its confirmation requests.
import type { OpEvent } from "@quest3hud/core/ops/context";
import type { ServiceClient } from "@quest3hud/core/service/client";

import type { Io } from "./io.ts";
import { printable } from "./render.ts";

export interface StreamOptions {
  json: boolean;
  yes: boolean;
  noTools: boolean;
}

export type Confirmation = Extract<OpEvent, { type: "chat.confirm" }>;

/** Answers a destructive action the assistant waits on. A failure means the reply has moved on. */
export async function answerConfirmation(client: ServiceClient, event: Confirmation, allow: boolean) {
  const { threadId, toolCallId } = event;
  await client.invoke("chat.confirmTool", { threadId, toolCallId, allow }).catch(() => {});
}

export function createStreamPrinter(client: ServiceClient, io: Io, options: StreamOptions) {
  let midLine = false;
  let wroteText = false;
  let answering = Promise.resolve();

  const line = (text: string) => {
    if (options.json) return;
    io.write(`${midLine ? "\n" : ""}${text}\n`);
    midLine = false;
  };

  const decide = async (event: Confirmation): Promise<boolean> => {
    if (options.noTools) return false;
    if (options.yes) return true;
    if (!io.stdinIsTty) {
      io.writeError(`Refused ${event.name}: there is no terminal to ask on. --yes allows it.\n`);
      return false;
    }
    const target = printable(event.target);
    const answer = await io.ask(`Allow ${event.name}: ${target}? Type yes to continue: `);
    return answer.trim() === "yes";
  };

  return {
    onEvent(event: OpEvent): void {
      if (event.type === "chat.delta") {
        const text = printable(event.text);
        if (options.json || !text) return;
        io.write(text);
        wroteText = true;
        midLine = !text.endsWith("\n");
      } else if (event.type === "chat.toolCall") {
        line(`[tool] ${printable(event.name)}`);
      } else if (event.type === "chat.toolResult") {
        if (event.reason === "changed") line(`[tool] ${printable(String(event.result))}`);
        else if (!event.ok) line("[tool failed or was refused]");
      } else if (event.type === "chat.confirm") {
        // One question at a time.
        answering = answering.then(async () =>
          answerConfirmation(client, event, await decide(event)),
        );
      }
    },
    /** True when the reply has been printed as it arrived. */
    async finish(): Promise<boolean> {
      await answering;
      if (midLine) io.write("\n");
      midLine = false;
      return wroteText;
    },
  };
}
