import { limits } from "@quest3hud/schema/contract";
import { describe, expect, it } from "vitest";
import { notesOps } from "../../src/ops/notes.ts";
import { prefsOps } from "../../src/ops/prefs.ts";
import { createRegistry } from "../../src/ops/registry.ts";
import { defaultPcSettings, settingsOps } from "../../src/ops/settings.ts";
import { createTestContext } from "../../src/ops/testing.ts";

const registry = createRegistry(settingsOps);

describe("settings", () => {
  it("reads defaults, also in place of an unusable stored value", async () => {
    const ctx = createTestContext();
    await ctx.settings.set("appearance", "purple");
    expect((await registry.invoke(ctx, "settings.get")).output).toEqual(defaultPcSettings);
  });

  it("changes a subset and cleans the name", async () => {
    const ctx = createTestContext();
    const { output } = await registry.invoke(ctx, "settings.set", {
      pcName: "  Workshop\nPC ",
      appearance: "dark",
    });
    expect(output).toEqual({ pcName: "Workshop PC", appearance: "dark", startLinkAtLaunch: true });
    expect((await registry.invoke(ctx, "settings.get")).output).toEqual(output);
    expect(ctx.changes).toEqual([]);
  });

  it("rejects an unknown key, value or too long a name", async () => {
    const ctx = createTestContext();
    for (const input of [
      { port: 1 },
      { appearance: "purple" },
      { pcName: "x".repeat(limits.deviceNameMaxLength + 1) },
    ]) {
      await expect(registry.invoke(ctx, "settings.set", input)).rejects.toMatchObject({
        code: "invalid",
      });
    }
  });

  it("gives the file locations", async () => {
    const ctx = createTestContext();
    expect((await registry.invoke(ctx, "settings.paths")).output).toEqual(ctx.paths);
  });
});

describe("notes, prefs and settings operations", () => {
  it("all register, with every input field described", () => {
    const all = createRegistry([...notesOps, ...prefsOps, ...settingsOps]);
    expect(all.describeOps()).toHaveLength(notesOps.length + prefsOps.length + settingsOps.length);
  });
});
