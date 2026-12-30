import { OpError } from "@quest3hud/core/ops/errors";
import { allOps, createRegistry } from "@quest3hud/core/ops/registry";
import { createTestContext } from "@quest3hud/core/ops/testing";
import type { TestContext } from "@quest3hud/core/ops/testing";
import type { Op } from "@quest3hud/core/ops/types";
import { createLocalClient } from "@quest3hud/core/service/local";
import type { ServiceClient } from "@quest3hud/core/service/client";

import type { CliDeps } from "../src/cli.ts";
import { runCli } from "../src/cli.ts";
import type { Io } from "../src/io.ts";

export interface FakeIo extends Io {
  out: string;
  err: string;
  questions: string[];
  secretQuestions: string[];
  interrupt(): void;
}

export function fakeIo(
  options: { tty?: boolean; stdin?: string; answers?: string[]; secret?: string } = {},
): FakeIo {
  const answers = [...(options.answers ?? [])];
  let listener: (() => void) | undefined;
  const io: FakeIo = {
    out: "",
    err: "",
    questions: [],
    secretQuestions: [],
    stdinIsTty: options.tty ?? false,
    write: (text) => void (io.out += text),
    writeError: (text) => void (io.err += text),
    readStdin: async () => options.stdin ?? "",
    async ask(question) {
      io.questions.push(question);
      return answers.shift() ?? "";
    },
    async askSecret(question) {
      io.secretQuestions.push(question);
      return options.secret ?? "";
    },
    onInterrupt(next) {
      listener = next;
      return () => (listener = undefined);
    },
    interrupt: () => listener?.(),
  };
  return io;
}

/** A real in-process client over an in-memory context. */
export function fakeService(
  options: { ops?: readonly Op[]; context?: TestContext } = {},
) {
  const context = options.context ?? createTestContext();
  const registry = createRegistry(options.ops ?? allOps);
  const calls: { name: string; input: unknown }[] = [];
  let closes = 0;
  const local = createLocalClient({
    context,
    registry: {
      describeOps: registry.describeOps,
      invoke: (ctx, name, input) => {
        calls.push({ name, input });
        return registry.invoke(ctx, name, input);
      },
    },
    close: async () => void closes++,
  });
  return {
    context,
    calls,
    ops: registry.describeOps(),
    client: local as ServiceClient,
    closes: () => closes,
  };
}

const unused = async (): Promise<never> => {
  throw new OpError("unavailable", "Not provided by this test.");
};

export async function hud(
  argv: string[],
  service: ReturnType<typeof fakeService>,
  io: FakeIo = fakeIo(),
  overrides: Partial<CliDeps> = {},
) {
  const code = await runCli(argv, {
    io,
    ops: service.ops,
    connect: async () => service.client,
    host: unused,
    find: async () => null,
    serveMcp: unused,
    runFakeHeadset: unused,
    ...overrides,
  });
  return { code, out: io.out, err: io.err, io };
}
