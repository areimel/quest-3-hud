// `hud mcp`: every operation of the `mcp` surface as a tool, over stdio. Nothing but the
// protocol may reach stdout.
import { Server } from "@modelcontextprotocol/sdk/server/index.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { CallToolRequestSchema, ListToolsRequestSchema } from "@modelcontextprotocol/sdk/types.js";
import type { CallToolResult, Tool } from "@modelcontextprotocol/sdk/types.js";
import { OpError } from "@quest3hud/core/ops/errors";
import type { OpDescription } from "@quest3hud/core/ops/types";
import type { ServiceClient } from "@quest3hud/core/service/client";

import manifest from "../package.json" with { type: "json" };
import { shapeOf } from "./errors.ts";
import { answerConfirmation } from "./stream.ts";

export interface McpOptions {
  ops: readonly OpDescription[];
  connect(): Promise<ServiceClient>;
}

export function toolFor(op: OpDescription): Tool {
  const notes = [
    ...(op.destructive ? ["Destructive: it loses data."] : []),
    ...(op.streams
      ? [
          "The result comes when the reply is finished. Destructive actions the assistant wants " +
            "to take are refused when it is driven over MCP.",
        ]
      : []),
  ];
  return {
    name: op.toolName,
    description: [op.summary, ...notes].join(" "),
    inputSchema: op.inputSchema as Tool["inputSchema"],
    annotations: { readOnlyHint: !op.mutates, destructiveHint: op.destructive },
  };
}

/** One connection for the server's life, made at the first call and remade if the host goes. */
function sharedConnection(connect: () => Promise<ServiceClient>) {
  let pending: Promise<ServiceClient> | undefined;
  return {
    get(): Promise<ServiceClient> {
      pending ??= connect().then(
        (client) => {
          client.onClose(() => (pending = undefined));
          return client;
        },
        (error: unknown) => {
          pending = undefined;
          throw error;
        },
      );
      return pending;
    },
    async close(): Promise<void> {
      const client = await pending?.catch(() => undefined);
      pending = undefined;
      await client?.close();
    },
  };
}

export function createMcpServer({ ops, connect }: McpOptions) {
  const offered = ops.filter((op) => op.surfaces.includes("mcp"));
  const byTool = new Map(offered.map((op) => [op.toolName, op]));
  const connection = sharedConnection(connect);
  const server = new Server(
    { name: "quest3hud", version: manifest.version },
    { capabilities: { tools: {} } },
  );

  server.setRequestHandler(ListToolsRequestSchema, () => ({ tools: offered.map(toolFor) }));

  server.setRequestHandler(CallToolRequestSchema, async (request, extra) => {
    try {
      const op = byTool.get(request.params.name);
      if (!op) throw new OpError("not_found", `There is no tool called ${request.params.name}.`);
      const input = request.params.arguments ?? {};
      const client = await connection.get();
      const threadId = input["threadId"];
      // A cancelled reply is stopped, not left to write on.
      const stop = () => void client.invoke("chat.stop", { threadId }).catch(() => {});
      if (op.streams) extra.signal.addEventListener("abort", stop, { once: true });
      try {
        const { output } = await client.invoke(op.name, input, {
          signal: extra.signal,
          onEvent(event) {
            // Nobody can be asked here, and an unanswered request would hang the call.
            if (event.type === "chat.confirm") void answerConfirmation(client, event, false);
          },
        });
        return {
          content: [{ type: "text", text: JSON.stringify(output) }],
          structuredContent: output as Record<string, unknown>,
        } satisfies CallToolResult;
      } finally {
        extra.signal.removeEventListener("abort", stop);
      }
    } catch (error) {
      const shape = shapeOf(error);
      return {
        isError: true,
        content: [{ type: "text", text: `error (${shape.code}): ${shape.message}` }],
        structuredContent: { error: shape },
      } satisfies CallToolResult;
    }
  });

  return {
    server,
    async close(): Promise<void> {
      await server.close();
      await connection.close();
    },
  };
}

/** Runs until the client closes stdin or the process is told to stop. */
export async function serveMcp(options: McpOptions): Promise<void> {
  // A stray console.log in a library would break the protocol.
  console.log = console.info = console.debug = console.error;
  const mcp = createMcpServer(options);
  const ended = new Promise<void>((resolve) => {
    process.stdin.once("end", resolve);
    process.stdin.once("close", resolve);
    process.once("SIGINT", () => resolve());
    process.once("SIGTERM", () => resolve());
  });
  await mcp.server.connect(new StdioServerTransport());
  await ended;
  await mcp.close();
  process.stdin.destroy();
}
