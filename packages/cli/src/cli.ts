// The command tree: one command per operation on the `cli` surface, plus the few built-ins.
import { OpError } from "@quest3hud/core/ops/errors";
import type { OpDescription } from "@quest3hud/core/ops/types";
import type { ServiceClient } from "@quest3hud/core/service/client";
import type { SocketClient } from "@quest3hud/core/service/socket-client";
import type { FakeHeadsetOptions } from "@quest3hud/core/sim/demo";
import { Command, CommanderError, InvalidArgumentError } from "commander";

import { EXIT_CODES, reportError } from "./errors.ts";
import { addFields, fieldsOf, kebab } from "./flags.ts";
import { secretInputs } from "./inputHints.ts";
import type { Io } from "./io.ts";
import { fakeHeadset, pairHeadset } from "./pairing.ts";
import type { FakeHeadsetTarget } from "./pairing.ts";
import { render } from "./render.ts";
import { runOp } from "./runOp.ts";
import { stopService } from "./stopService.ts";

export interface CliDeps {
  io: Io;
  ops: readonly OpDescription[];
  /** A client of the running service, starting one if there is none. */
  connect(): Promise<ServiceClient>;
  /** Becomes the host, unless another process is already. */
  host(): Promise<ServiceClient>;
  /** The running service, or null. Never starts one. */
  find(): Promise<{ client: SocketClient; socket: string } | null>;
  serveMcp(): Promise<void>;
  runFakeHeadset(options: FakeHeadsetOptions): Promise<void>;
}

/** Commands that are not operations, as their paths. `pair` shares its name with a group. */
export const builtinCommands = [
  "service",
  "service status",
  "service stop",
  "mcp",
  "ops",
  "pair",
  "dev fake-headset",
] as const;

interface Globals {
  json?: boolean;
  yes?: boolean;
}

interface Result {
  exitCode: number;
}

const globals = (command: Command) => command.optsWithGlobals<Globals>();

function addOpCommand(group: Command, op: OpDescription, deps: CliDeps): void {
  const verb = kebab(op.verb);
  const secrets = secretInputs(op);
  const command = group.command(verb).summary(op.summary);
  if (verb !== op.verb) command.alias(op.verb);
  command.description(
    [
      op.summary,
      ...(op.destructive ? ["Destructive: asks first, or needs --yes."] : []),
      ...(secrets.length
        ? [`Never a flag: ${secrets.join(", ")} is read from a hidden prompt, or from stdin.`]
        : []),
    ].join("\n"),
  );
  command.option("--input <json>", "The whole input as a JSON object; - reads it from stdin");
  if (op.streams) {
    command.option("--no-tools", "Refuse the assistant's destructive actions without asking");
  }
  const readFlags = addFields(command, fieldsOf(op.inputSchema, secrets));
  command.action(async () => {
    const { json, yes } = globals(command);
    const { input, tools } = command.opts<{ input?: string; tools?: boolean }>();
    await runOp(
      {
        op,
        inputSource: input,
        flags: readFlags(),
        json: !!json,
        yes: !!yes,
        noTools: tools === false,
      },
      deps,
    );
  });
}

function parsePort(text: string): number {
  const port = Number(text);
  if (!Number.isInteger(port) || port < 1 || port > 65535) {
    throw new InvalidArgumentError("Expected a port number.");
  }
  return port;
}

function addServiceCommands(program: Command, deps: CliDeps): void {
  const { io } = deps;
  const service = program
    .command("service")
    .summary("Run the HUD service in the foreground")
    .description("Become the host of the HUD database and headset link. Ctrl-C stops it.");
  service.action(async () => {
    const client = await deps.host();
    if (client.role === "client") {
      await client.close();
      io.writeError("The HUD service is already running.\n");
      return;
    }
    // The open socket keeps the process alive.
    io.writeError("The HUD service is running. Ctrl-C stops it.\n");
  });

  service
    .command("status")
    .description("Say whether the service is running.")
    .action(async (_, command: Command) => {
      const found = await deps.find();
      const status = found ? { running: true, socket: found.socket } : { running: false };
      await found?.client.close();
      io.write(globals(command).json ? `${JSON.stringify(status, null, 2)}\n` : render(status));
    });

  service
    .command("stop")
    .description("Stop a service that runs without the desktop app.")
    .action(async (_, command: Command) => {
      const status = { running: false, stopped: await stopService(deps.find) };
      io.write(globals(command).json ? `${JSON.stringify(status, null, 2)}\n` : render(status));
    });
}

function addBuiltins(program: Command, deps: CliDeps, result: Result): void {
  const { io } = deps;
  addServiceCommands(program, deps);

  program
    .command("mcp")
    .description("Serve the operations as MCP tools over stdio.")
    .action(() => deps.serveMcp());

  program
    .command("ops")
    .description("List every operation; --json gives their full descriptions.")
    .action((_, command: Command) => {
      if (globals(command).json) return io.write(`${JSON.stringify(deps.ops, null, 2)}\n`);
      const rows = deps.ops.map((op) => ({
        operation: op.name,
        surfaces: op.surfaces.join(","),
        summary: op.summary,
      }));
      io.write(render(rows));
    });

  const pair = program.commands.find((c) => c.name() === "pair") ?? program.command("pair");
  pair.description("Pair the headset: show the code and wait. The subcommands are single steps.");
  pair.action(async (_, command: Command) => {
    const client = await deps.connect();
    try {
      result.exitCode = await pairHeadset(client, io, !!globals(command).json);
    } finally {
      await client.close();
    }
  });

  program
    .command("dev")
    .description("Developer tools.")
    .command("fake-headset")
    .description("Act as a headset: pair, sync and make small edits. Ctrl-C stops it.")
    .option("--uri <link>", "The q3hud://pair link; a new offer is made if nothing is given")
    .option("--address <ip>", "The PC's address, with --code")
    .option("--port <n>", "The PC's port", parsePort)
    .option("--code <code>", "The typed pairing code, with --address")
    .action((target: FakeHeadsetTarget) =>
      fakeHeadset(target, { io, connect: deps.connect, run: deps.runFakeHeadset }),
    );
}

export function buildProgram(deps: CliDeps, result: Result = { exitCode: 0 }): Command {
  const program = new Command("hud")
    .description("Command line and MCP server for the Quest 3 HUD companion.")
    .option("--json", "Print the result as JSON and nothing else")
    .option("--yes", "Do not ask before destructive actions")
    .configureHelp({ showGlobalOptions: true })
    // Errors are printed by `runCli`, in its own form. Subcommands inherit both settings.
    .exitOverride()
    .configureOutput({
      writeOut: (text) => deps.io.write(text),
      writeErr: (text) => deps.io.writeError(text),
      outputError: () => {},
    });

  const groups = new Map<string, Command>();
  for (const op of deps.ops.filter((o) => o.surfaces.includes("cli"))) {
    const name = kebab(op.group);
    let group = groups.get(name);
    if (!group) {
      if (["service", "mcp", "ops", "dev", "help"].includes(name)) {
        throw new Error(`The operation group ${name} has the name of a built-in command.`);
      }
      group = program.command(name).description(`Operations on ${name}.`);
      groups.set(name, group);
    }
    addOpCommand(group, op, deps);
  }
  addBuiltins(program, deps, result);
  return program;
}

/** Commander quotes what it rejects, which for these commands may be a key. */
function namesSecretCommand(argv: readonly string[], ops: readonly OpDescription[]): boolean {
  return ops.some(
    (op) =>
      secretInputs(op).length > 0 &&
      argv.includes(kebab(op.group)) &&
      (argv.includes(kebab(op.verb)) || argv.includes(op.verb)),
  );
}

/** `argv` without the node and script entries. Returns the exit code. */
export async function runCli(argv: readonly string[], deps: CliDeps): Promise<number> {
  const result: Result = { exitCode: 0 };
  const json = argv.includes("--json");
  try {
    await buildProgram(deps, result).parseAsync([...argv], { from: "user" });
    return result.exitCode;
  } catch (error) {
    if (!(error instanceof CommanderError)) return reportError(deps.io, error, json);
    if (error.exitCode === 0) return 0;
    // A group without a subcommand: its help has been printed.
    if (error.code === "commander.help") return EXIT_CODES.invalid;
    const message = namesSecretCommand(argv, deps.ops)
      ? "Bad arguments (not shown). Keys are never flags: use the prompt or stdin. See --help."
      : error.message.replace(/^error: /, "");
    return reportError(deps.io, new OpError("invalid", message), json);
  }
}
