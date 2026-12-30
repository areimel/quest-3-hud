import { describe, expect, it } from "vitest";
import type { LinkControl, LinkStatus } from "../../src/ops/context.ts";
import { describeOps, invoke } from "../../src/ops/registry.ts";
import { createTestContext } from "../../src/ops/testing.ts";

describe("link operations", () => {
  const calls: string[] = [];
  let status: LinkStatus & { problem?: string } = {
    connected: true,
    headset: null,
    port: 47800,
    lastSyncMs: null,
    rejected: [{ id: "timer", code: "invalid", message: "bad" }],
  };
  const link = {
    status: async () => status,
    disconnect: async () => {
      calls.push("disconnect");
      status = { ...status, connected: false };
    },
    setPort: async (port: number) => {
      calls.push(`port ${port}`);
      status = { ...status, port, problem: "Port 5000 is in use by another program." };
    },
  } as Partial<LinkControl> as LinkControl;
  const ctx = createTestContext({ overrides: { link } });

  it("reports the status, disconnects and changes the port", async () => {
    const run = async (name: string, input = {}) => (await invoke(ctx, name, input)).output;
    expect(await run("link.status")).toEqual(status);
    expect(await run("link.disconnect")).toMatchObject({ connected: false });
    expect(await run("link.setPort", { port: 5000 })).toMatchObject({
      port: 5000,
      problem: expect.stringContaining("in use"),
    });
    expect(calls).toEqual(["disconnect", "port 5000"]);
  });

  it("refuses a port out of range", async () => {
    await expect(invoke(ctx, "link.setPort", { port: 70000 })).rejects.toMatchObject({
      code: "invalid",
    });
  });
});
