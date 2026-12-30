import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

import { createAiControl } from "../../src/ai/scan.ts";
import { invoke } from "../../src/ops/registry.ts";
import { createTestContext } from "../../src/ops/testing.ts";
import type { TestContext } from "../../src/ops/testing.ts";

const KEY = "sk-test-do-not-leak-123";
const scan = {
  id: "s1",
  savedUtcMs: 1,
  label: "scissors",
  confidence: 0.5,
  distanceMetres: 0,
  description: { name: "Old", category: "", summary: "", details: [] },
  notes: "keep",
  tags: [],
};
const proposal = { name: "New", category: "Tool", summary: "Sharp.", details: [] };

beforeEach(() => {
  vi.stubEnv("ANTHROPIC_API_KEY", "");
  vi.stubEnv("OPENAI_API_KEY", "");
});
afterEach(() => void vi.unstubAllEnvs());

function withScan(describeScan: TestContext["ai"]["describeScan"]) {
  const ctx = createTestContext({ documents: { "scan/s1": scan } });
  ctx.ai = { ...ctx.ai, describeScan };
  return ctx;
}

describe("ai operations", () => {
  it("stores a key without ever returning or logging it", async () => {
    const ctx = createTestContext();
    const set = await invoke(ctx, "ai.setKey", { provider: "openai", key: KEY });
    const listed = await invoke(ctx, "ai.providers");
    expect(listed.output).toMatchObject({
      vision: { provider: "openai" },
      chat: { provider: "openai" },
    });
    expect(listed.output.providers.find((p) => p.id === "openai")?.hasKey).toBe(true);
    const bad = await invoke(ctx, "ai.setKey", { provider: "openai", key: `${KEY} x` }).catch(
      (e: Error) => e.message,
    );
    expect(JSON.stringify([set, listed, bad, ctx.logs, ctx.events])).not.toContain(KEY);
    await invoke(ctx, "ai.removeKey", { provider: "openai" });
    expect((await invoke(ctx, "ai.providers")).output.vision).toBeNull();
  });

  it("drops the local key when the server address changes", async () => {
    const ctx = createTestContext();
    const set = (input: object) => invoke(ctx, "ai.setKey", { provider: "local", ...input });
    await set({ baseUrl: "http://localhost:11434", key: KEY });
    await set({ baseUrl: "http://localhost:11434/v1" });
    expect(await ctx.secrets.has("local")).toBe(true);
    await set({ baseUrl: "http://192.168.1.9:1234/v1" });
    expect(await ctx.secrets.has("local")).toBe(false);
    await expect(set({ baseUrl: "file:///etc" })).rejects.toMatchObject({ code: "invalid" });
  });

  it("returns a proposal without saving, then saves onto the latest scan", async () => {
    const ctx = withScan(async () => {
      await ctx.store.commit([{ id: "scan/s1", body: { ...scan, notes: "edited meanwhile" } }]);
      return proposal;
    });
    const first = await invoke(ctx, "ai.describeScan", { scanId: "s1" });
    expect(first.output).toEqual({ description: proposal, saved: false });
    expect((await ctx.store.get<typeof scan>("scan/s1"))?.body.description.name).toBe("Old");
    await invoke(ctx, "ai.describeScan", { scanId: "s1", save: true });
    expect((await ctx.store.get("scan/s1"))?.body).toMatchObject({
      description: proposal,
      notes: "edited meanwhile",
    });
  });

  it("does not bring back a scan deleted during the call", async () => {
    const ctx = withScan(async () => {
      await ctx.store.commit([{ id: "scan/s1", deleted: true }]);
      return proposal;
    });
    await expect(invoke(ctx, "ai.describeScan", { scanId: "s1", save: true })).rejects.toMatchObject(
      { code: "not_found" },
    );
    expect(await ctx.store.get("scan/s1")).toBeNull();
  });

  it("says why a scan cannot be described", async () => {
    const ctx = createTestContext({ documents: { "scan/s1": scan } });
    ctx.ai = createAiControl({ ...ctx, keys: null, env: {} });
    await expect(invoke(ctx, "ai.describeScan", { scanId: "s1" })).rejects.toMatchObject({
      message: "This PC does not have the scan's picture.",
    });
    expect((await invoke(ctx, "ai.testProvider", { provider: "anthropic" })).output).toEqual({
      ok: false,
      message: "No Anthropic key is set up on the PC.",
    });
  });
});
