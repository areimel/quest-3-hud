import { describe, expect, it } from "vitest";
import type { LinkControl, PairStatus } from "../../src/ops/context.ts";
import { describeOps, invoke } from "../../src/ops/registry.ts";
import { createTestContext } from "../../src/ops/testing.ts";

function fakeLink() {
  const calls: string[] = [];
  let status: PairStatus = {
    offer: "open",
    expiresAtMs: 5,
    headset: { deviceId: "hs_00000000000000aa", name: "Quest 3" },
  };
  const link = {
    startPairing: async () => ({
      uri: "q3hud://pair?v=1",
      addresses: ["192.168.1.20"],
      port: 47800,
      code: "7K3M-9QXT",
      expiresAtMs: 5,
    }),
    pairingStatus: async () => status,
    cancelPairing: async () => {
      calls.push("cancel");
      status = { ...status, offer: "none", expiresAtMs: null };
    },
    forget: async () => {
      calls.push("forget");
      status = { ...status, headset: null };
    },
  } as Partial<LinkControl> as LinkControl;
  return { calls, ctx: createTestContext({ overrides: { link } }) };
}

describe("pair operations", () => {
  it("starts, reports, cancels and forgets through the link control", async () => {
    const { ctx, calls } = fakeLink();
    const run = async (name: string) => (await invoke(ctx, name, {})).output;
    expect(await run("pair.start")).toMatchObject({ code: "7K3M-9QXT", port: 47800 });
    expect(await run("pair.status")).toMatchObject({ offer: "open" });
    expect(await run("pair.cancel")).toMatchObject({ offer: "none" });
    expect(await run("pair.forget")).toMatchObject({ headset: null });
    expect(calls).toEqual(["cancel", "forget"]);
    expect(ctx.logs).toEqual([]);
  });

  it("asks before forgetting and keeps pair.start from the assistant", () => {
    const by = new Map(describeOps().map((op) => [op.name, op]));
    expect(by.get("pair.forget")?.destructive).toBe(true);
    expect(by.get("pair.start")?.surfaces).not.toContain("chat");
  });
});
