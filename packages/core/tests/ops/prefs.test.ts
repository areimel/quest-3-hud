import { limits } from "@quest3hud/schema/contract";
import { defaultDocuments } from "@quest3hud/schema/documents/kinds";
import { defaultPrefs } from "@quest3hud/schema/documents/prefs";
import { shippedProfile } from "@quest3hud/schema/shipped";
import { describe, expect, it } from "vitest";
import type { DocumentId } from "../../src/ops/context.ts";
import { prefsOps } from "../../src/ops/prefs.ts";
import { createRegistry } from "../../src/ops/registry.ts";
import { createTestContext } from "../../src/ops/testing.ts";

const registry = createRegistry(prefsOps);

function setup(extra: Partial<Record<DocumentId, unknown>> = {}) {
  const seed = Object.fromEntries(defaultDocuments().map(({ id, body }) => [id, body]));
  const ctx = createTestContext({ documents: { ...seed, ...extra } });
  const run = async (name: string, input?: unknown) =>
    (await registry.invoke(ctx, name, input)).output;
  return { ctx, run };
}

describe("prefs", () => {
  it("reads the shared preferences", async () => {
    expect(await setup().run("prefs.get")).toEqual(defaultPrefs());
  });

  it("changes a subset and clamps the numbers", async () => {
    const { ctx, run } = setup();
    const set = await run("prefs.set", { use24Hour: false, brightness: 5, curveRadius: 0 });
    expect(set).toEqual({
      ...defaultPrefs(),
      use24Hour: false,
      brightness: limits.prefs.brightness.max,
      visor: { curveRadius: limits.prefs.curveRadius.min },
    });
    expect((await ctx.store.get("prefs"))?.body).toEqual(set);
  });

  it("activates a shipped or stored profile, ignoring case", async () => {
    const { run } = setup({ "profile/mine": { ...shippedProfile("desk"), id: "mine" } });
    expect(await run("prefs.set", { activeProfileId: "Desk" })).toMatchObject({
      activeProfileId: "desk",
    });
    expect(await run("prefs.set", { activeProfileId: "MINE" })).toMatchObject({
      activeProfileId: "mine",
    });
  });

  it("refuses a profile that does not exist", async () => {
    const { ctx, run } = setup();
    await expect(run("prefs.set", { activeProfileId: "gone" })).rejects.toMatchObject({
      code: "not_found",
    });
    expect(ctx.changes).toEqual([]);
  });

  it("writes nothing when nothing changes, even with no stored document", async () => {
    const ctx = createTestContext();
    await registry.invoke(ctx, "prefs.set", {});
    await registry.invoke(ctx, "prefs.set", { use24Hour: true });
    expect(ctx.changes).toEqual([]);
  });
});
