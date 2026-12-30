// The product rule: every operation is on every generated surface, unless the registry says so,
// and nothing else is, apart from the named built-ins.
import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { InMemoryTransport } from "@modelcontextprotocol/sdk/inMemory.js";
import { allOps, describeOps, surfaceExceptions } from "@quest3hud/core/ops/registry";
import type { Surface } from "@quest3hud/core/ops/types";
import type { Command } from "commander";
import { describe, expect, it } from "vitest";

import { buildProgram, builtinCommands } from "../src/cli.ts";
import { kebab } from "../src/flags.ts";
import { secretInputs } from "../src/inputHints.ts";
import { createMcpServer } from "../src/mcp.ts";
import { fakeIo, fakeService } from "./helpers.ts";

const ops = describeOps();

function expected(surface: Surface) {
  return ops.filter(
    (op) =>
      !surfaceExceptions.some(
        (e) =>
          e.surface === surface &&
          (e.match === op.name || (e.match.endsWith(".*") && op.name.startsWith(e.match.slice(0, -1)))),
      ),
  );
}

function leaves(command: Command, path: string[] = []): { path: string; command: Command }[] {
  return command.commands.flatMap((child) => {
    const here = [...path, child.name()];
    const own = child.commands.length === 0 || builtinCommands.includes(here.join(" ") as never);
    return [...(own ? [{ path: here.join(" "), command: child }] : []), ...leaves(child, here)];
  });
}

const commandPath = (op: (typeof ops)[number]) => `${kebab(op.group)} ${kebab(op.verb)}`;

describe("parity", () => {
  const service = fakeService();
  const program = buildProgram({
    io: fakeIo(),
    ops,
    connect: async () => service.client,
    host: async () => service.client,
    find: async () => null,
    serveMcp: async () => {},
    runFakeHeadset: async () => {},
  });
  const commands = leaves(program);
  const cliOps = expected("cli");

  it("describes every operation", () => {
    expect(ops.map((op) => op.name)).toEqual(allOps.map((op) => op.name));
  });

  it("has a command for every operation on the cli surface, and no other but the built-ins", () => {
    const paths = commands.map((c) => c.path);
    expect(new Set(paths).size).toBe(paths.length);
    expect(new Set(paths)).toEqual(new Set([...cliOps.map(commandPath), ...builtinCommands]));
  });

  it("has no two operations on one command path, alias or tool name", () => {
    expect(new Set(ops.map(commandPath)).size).toBe(ops.length);
    expect(new Set(ops.map((op) => op.toolName)).size).toBe(ops.length);
    for (const group of program.commands) {
      const names = group.commands.flatMap((c) => [c.name(), ...c.aliases()]);
      expect(new Set(names).size).toBe(names.length);
    }
  });

  it("has flags that map onto the input properties, one each, except secrets", () => {
    for (const op of cliOps) {
      const { command } = commands.find((c) => c.path === commandPath(op))!;
      const properties = Object.keys(op.inputSchema["properties"] ?? {});
      const flags = command.options
        .map((option) => option.long!.slice(2))
        .filter((flag) => flag !== "input" && !(op.streams && flag === "no-tools"));
      const mapped = flags.map((flag) => {
        const bare = flag.replace(/^no-/, "");
        return properties.find((p) =>
          [kebab(p), `${kebab(p)}-json`, `${kebab(p)}-value`].includes(bare),
        );
      });
      expect(mapped, op.name).not.toContain(undefined);
      const secrets = secretInputs(op);
      expect(new Set(mapped), op.name).toEqual(
        new Set(properties.filter((p) => !secrets.includes(p))),
      );
    }
  });

  it("has a tool for every operation on the mcp surface, and no other", async () => {
    const mcp = createMcpServer({ ops, connect: async () => service.client });
    const [serverSide, clientSide] = InMemoryTransport.createLinkedPair();
    const client = new Client({ name: "test", version: "1" });
    await Promise.all([mcp.server.connect(serverSide), client.connect(clientSide)]);
    const { tools } = await client.listTools();
    expect(tools.map((tool) => tool.name)).toEqual(expected("mcp").map((op) => op.toolName));
    for (const tool of tools) expect(tool.name).toMatch(/^[a-zA-Z0-9_-]{1,64}$/);
    await client.close();
    await mcp.close();
  });
});
