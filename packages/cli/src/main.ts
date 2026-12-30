// The `hud` entry: wires the command line to the real service.
import "./quietWarnings.ts";

import { allOps, createRegistry, describeOps } from "@quest3hud/core/ops/registry";
import { createCompanionContext } from "@quest3hud/core/service/compose";
import { connectOrHost, connectToHost } from "@quest3hud/core/service/connect";
import { resolvePaths } from "@quest3hud/core/service/paths";
import { runFakeHeadset } from "@quest3hud/core/sim/demo";

import { runCli } from "./cli.ts";
import type { CliDeps } from "./cli.ts";
import { reportError } from "./errors.ts";
import { processIo } from "./io.ts";
import { serveMcp } from "./mcp.ts";

// This script again, with the same loader flags, as the headless host.
const spawn = {
  command: process.execPath,
  args: [...process.execArgv, process.argv[1]!, "service"],
};
const ops = describeOps();
const connect = () => connectOrHost({ spawn });

const deps: CliDeps = {
  io: processIo(),
  ops,
  connect,
  host: () =>
    connectOrHost({
      createContext: createCompanionContext({ cipher: null }),
      registry: createRegistry(allOps),
    }),
  async find() {
    const paths = resolvePaths();
    const client = await connectToHost(paths);
    return client && { client, socket: paths.socket };
  },
  serveMcp: () => serveMcp({ ops, connect }),
  runFakeHeadset,
};

// No top-level await: the bundle is CommonJS.
void runCli(process.argv.slice(2), deps)
  .catch((error: unknown) => reportError(deps.io, error, false))
  .then((code) => {
    process.exitCode = code;
  });
