import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { InMemoryTransport } from "@modelcontextprotocol/sdk/inMemory.js";
import { createTestContext } from "@quest3hud/core/ops/testing";
import { afterEach, describe, expect, it } from "vitest";

import { createMcpServer } from "../src/mcp.ts";
import { fakeService } from "./helpers.ts";

let close: (() => Promise<void>) | undefined;
afterEach(() => close?.());

async function mcpClient(service = fakeService()) {
  const mcp = createMcpServer({ ops: service.ops, connect: async () => service.client });
  const [serverSide, clientSide] = InMemoryTransport.createLinkedPair();
  const client = new Client({ name: "test", version: "1" });
  await Promise.all([mcp.server.connect(serverSide), client.connect(clientSide)]);
  close = async () => {
    await client.close();
    await mcp.close();
  };
  const call = (name: string, args: Record<string, unknown> = {}) =>
    client.callTool({ name, arguments: args });
  return { client, call, service };
}

describe("mcp", () => {
  it("offers schemas and annotations from the operations", async () => {
    const { client } = await mcpClient();
    const { tools } = await client.listTools();
    const tool = (name: string) => tools.find((t) => t.name === name)!;
    expect(tool("notes_lists").annotations).toEqual({ readOnlyHint: true, destructiveHint: false });
    expect(tool("notes_deleteList").annotations?.destructiveHint).toBe(true);
    expect(tool("notes_deleteList").description).toContain("Destructive");
    expect(tool("notes_addLine").inputSchema.required).toEqual(["listId", "text"]);
    expect(tool("chat_send").description).toContain("refused");
  });

  it("calls an operation and returns structured content and text", async () => {
    const { call } = await mcpClient();
    const result = await call("notes_createList", { name: "Shop" });
    expect(result.isError).toBeFalsy();
    const content = result.content as { text: string }[];
    expect(JSON.parse(content[0]!.text)).toEqual(result.structuredContent);
  });

  it("reports an OpError as a tool error", async () => {
    const { call } = await mcpClient();
    for (const [name, code] of [["notes_get", "not_found"], ["no_such", "not_found"]] as const) {
      const result = await call(name, name === "notes_get" ? { listId: "nowhere" } : {});
      expect(result.isError).toBe(true);
      expect(result.structuredContent).toMatchObject({ error: { code } });
    }
  });

  it("refuses the assistant's destructive actions at once", async () => {
    const context = createTestContext();
    let answer: (allow: boolean) => void = () => {};
    context.chat.confirmTool = async (_thread, _call, allow) => answer(allow);
    context.chat.send = async (ctx, threadId) => {
      const allowed = new Promise<boolean>((resolve) => (answer = resolve));
      ctx.emit({ type: "chat.confirm", threadId, toolCallId: "t", name: "x", input: {}, target: "x", fingerprint: "f" });
      return { id: "m", role: "assistant", text: `allowed: ${await allowed}`, createdMs: 1 };
    };
    const { call } = await mcpClient(fakeService({ context }));
    const result = await call("chat_send", { threadId: "a", text: "delete it all" });
    expect(result.structuredContent).toMatchObject({ message: { text: "allowed: false" } });
  });
});
