// One command that is an operation: input, confirmation, call, output.
import { OpError } from "@quest3hud/core/ops/errors";
import type { OpDescription } from "@quest3hud/core/ops/types";
import type { ServiceClient } from "@quest3hud/core/service/client";

import type { Io } from "./io.ts";
import { buildInput } from "./opInput.ts";
import { printable, render } from "./render.ts";
import { createStreamPrinter } from "./stream.ts";

export interface OpCall {
  op: OpDescription;
  inputSource: string | undefined;
  flags: Record<string, unknown>;
  json: boolean;
  yes: boolean;
  noTools: boolean;
}

export interface OpDeps {
  io: Io;
  connect(): Promise<ServiceClient>;
}

async function confirmDestructive(call: OpCall, input: unknown, io: Io): Promise<void> {
  if (!call.op.destructive || call.yes) return;
  if (!io.stdinIsTty) {
    throw new OpError(
      "refused",
      `${call.op.name} loses data. There is no terminal to ask on; pass --yes to run it.`,
    );
  }
  io.writeError(`${call.op.summary}\n${printable(JSON.stringify(input))}\n`);
  if ((await io.ask("Type yes to continue: ")).trim() !== "yes") {
    throw new OpError("refused", "Not confirmed; nothing was changed.");
  }
}

function withoutSecrets(error: unknown, secrets: string[]): unknown {
  if (!(error instanceof OpError)) return error;
  const message = secrets.reduce((text, secret) => text.replaceAll(secret, "***"), error.message);
  return new OpError(error.code, message);
}

export async function runOp(call: OpCall, { io, connect }: OpDeps): Promise<void> {
  const { op, json } = call;
  const { input, secrets } = await buildInput(op, call.inputSource, call.flags, io);
  try {
    await confirmDestructive(call, input, io);
    const client = await connect();
    try {
      const stream = op.streams ? createStreamPrinter(client, io, call) : undefined;
      // Ctrl-C ends a reply properly, so what was written so far is kept.
      const threadId = input["threadId"];
      const offInterrupt =
        stream && typeof threadId === "string"
          ? io.onInterrupt(() => void client.invoke("chat.stop", { threadId }).catch(() => {}))
          : undefined;
      try {
        const { output } = await client.invoke(
          op.name,
          input,
          stream ? { onEvent: stream.onEvent } : {},
        );
        const shown = await stream?.finish();
        if (json) io.write(`${JSON.stringify(output, null, 2)}\n`);
        else if (!shown) io.write(render(output));
      } finally {
        offInterrupt?.();
      }
    } finally {
      await client.close();
    }
  } catch (error) {
    throw withoutSecrets(error, secrets);
  }
}
