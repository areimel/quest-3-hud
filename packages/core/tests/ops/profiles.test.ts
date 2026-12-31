import { SHIPPED_PROFILE_IDS } from "@quest3hud/schema/contract";
import { defaultDocuments } from "@quest3hud/schema/documents/kinds";
import type { Prefs } from "@quest3hud/schema/documents/prefs";
import { defaultPrefs } from "@quest3hud/schema/documents/prefs";
import type { Profile } from "@quest3hud/schema/documents/profile";
import { defaultProfile } from "@quest3hud/schema/documents/profile";
import { shippedProfile, shippedThemes } from "@quest3hud/schema/shipped";
import { describe, expect, it } from "vitest";
import type { DocumentId } from "../../src/ops/context.ts";
import { profileOps } from "../../src/ops/profiles.ts";
import { createRegistry } from "../../src/ops/registry.ts";
import { createTestContext } from "../../src/ops/testing.ts";

const registry = createRegistry(profileOps);

function run(extra: Partial<Record<DocumentId, unknown>> = {}) {
  const seed = Object.fromEntries(defaultDocuments().map(({ id, body }) => [id, body]));
  const ctx = createTestContext({ documents: { ...seed, ...extra } });
  // The tests assert on the shape, so the output is left untyped.
  const op = async (name: string, input?: unknown): Promise<any> =>
    (await registry.invoke(ctx, name, input)).output;
  return { ctx, op };
}

const stored = (id: string, name: string): Partial<Record<DocumentId, unknown>> => ({
  [`profile/${id}`]: defaultProfile(id, name),
});

describe("registry", () => {
  it("accepts every operation and marks the destructive ones", () => {
    const ops = createRegistry(profileOps).describeOps();
    expect(ops).toHaveLength(23);
    expect(ops.filter((op) => op.destructive).map((op) => op.verb).sort()).toEqual(
      ["delete", "removeGroup", "removeWidget", "reset"],
    );
  });
});

describe("reading", () => {
  it("lists shipped profiles first, then own ones by file name, marking the active one", async () => {
    const edited = { ...shippedProfile("desk"), name: "My desk" };
    const { op } = run({
      ...stored("zed", "Zed"),
      ...stored("abc-2", "Second"),
      ...stored("abc", "First"),
      "profile/desk": edited,
      prefs: { ...defaultPrefs(), activeProfileId: "zed" },
    });
    const { profiles } = await op("profiles.list");
    // "abc-2.json" sorts before "abc.json", as on the headset.
    expect(profiles.map((p: any) => p.id)).toEqual([...SHIPPED_PROFILE_IDS, "abc-2", "abc", "zed"]);
    expect(profiles[1]).toMatchObject({ name: "My desk", shipped: true, modified: true, active: false });
    expect(profiles[0]).toMatchObject({ shipped: true, modified: false });
    expect(profiles[5]).toMatchObject({ shipped: false, modified: false, active: true });
  });

  it("gets the active profile with its layout", async () => {
    const { op } = run();
    const result = await op("profiles.get");
    expect(result.profile).toEqual(shippedProfile("workbench"));
    expect(result).toMatchObject({ shipped: true, modified: false, active: true });
    const left = result.layout.sections.find((s: any) => s.id === "Left");
    expect(left.placed).toMatchObject([{ groupId: "g-left", index: 0, widget: "notes", form: "Edge" }]);
    expect(left.placed[0].rect).toEqual(left.rect);
    expect(result.layout.sections).toHaveLength(9);
  });

  it("resolves a name ignoring case and refuses an unknown or ambiguous one", async () => {
    const { op } = run({ ...stored("a", "Twin"), ...stored("b", "Twin") });
    expect((await op("profiles.get", { profileId: "WORKBENCH" })).profile.id).toBe("workbench");
    expect((await op("profiles.get", { profileId: "roam" })).profile.id).toBe("roam");
    await expect(op("profiles.get", { profileId: "twin" })).rejects.toMatchObject({ code: "invalid" });
    await expect(op("profiles.get", { profileId: "nope" })).rejects.toMatchObject({ code: "not_found" });
  });

  it("gives reference data", async () => {
    const { op } = run();
    const { widgets } = await op("profiles.listWidgets");
    const notes = widgets.find((w: any) => w.id === "notes");
    expect(notes.options).toEqual([expect.objectContaining({ key: "list", values: ["Bench", "To-do"], multiple: false })]);
    expect(widgets.find((w: any) => w.id === "resources").options).toEqual([
      expect.objectContaining({ key: "skin", name: "Skin", values: expect.arrayContaining(["Bars"]), multiple: false }),
      expect.objectContaining({ key: "show", name: "Readings", multiple: true, labels: expect.objectContaining({ temperature: "Temp" }) }),
    ]);
    expect(notes.sections).not.toContain("Centre");
    expect(widgets.find((w: any) => w.id === "heading").sections).toEqual(["TopCenter", "BottomCenter"]);
    for (const id of ["location", "motion", "phone"]) {
      const widget = widgets.find((w: any) => w.id === id);
      expect(widget.sections).toEqual(expect.arrayContaining(["TopLeft", "TopCenter"]));
      expect(widget.options).toEqual([]);
    }
    const { themes } = await op("profiles.listThemes");
    expect(themes.map((t: any) => t.id)).toEqual(shippedThemes().map((t) => t.id));
    expect(themes[0].primary).toBe(shippedThemes()[0]!.primary);
    const { sections, bounds } = await op("profiles.listSections");
    expect(sections).toHaveLength(9);
    expect(bounds.width).toBeGreaterThan(sections[0].rect.width);
  });
});

describe("whole profiles", () => {
  it("creates, duplicates and renames without changing ids", async () => {
    const { op, ctx } = run();
    const created = await op("profiles.create", { name: "  Desk ", themeId: "phosphor" });
    expect(created.profile).toMatchObject({ id: "desk-2", name: "Desk", themeId: "phosphor", widgetCount: 0 });
    const copy = await op("profiles.duplicate", { profileId: "workbench" });
    expect(copy.profile).toMatchObject({ id: "workbench-copy", name: "Workbench copy", shipped: false });
    expect(copy.profile.widgetCount).toBe(5);
    const renamed = await op("profiles.rename", { profileId: "desk-2", name: "x".repeat(40) });
    expect(renamed.profile).toMatchObject({ id: "desk-2", name: "x".repeat(24) });
    await expect(op("profiles.create", { name: "  " })).rejects.toMatchObject({ code: "refused" });
    expect(await ctx.store.get("profile/workbench")).toBeNull();
  });

  it("stores an edit of a shipped profile and leaves the shipped one alone", async () => {
    const { op, ctx } = run();
    await op("profiles.rename", { profileId: "roam", name: "Roam" });
    expect(await ctx.store.get("profile/roam")).toBeNull();
    const before = shippedProfile("roam");
    const other = before.themeId === "aegis" ? "phosphor" : "aegis";
    const { profile } = await op("profiles.setTheme", { profileId: "roam", themeId: other });
    expect(profile).toMatchObject({ themeId: other, modified: true });
    expect((await ctx.store.get<Profile>("profile/roam"))?.body.themeId).toBe(other);
    expect(shippedProfile("roam")).toEqual(before);
  });

  it("resets by storing the shipped body", async () => {
    const { op, ctx } = run(stored("own", "Own"));
    await op("profiles.reset", { profileId: "desk" });
    expect(ctx.changes).toHaveLength(0);
    await op("profiles.setTheme", { profileId: "desk", themeId: "aegis" });
    const { profile } = await op("profiles.reset", { profileId: "desk" });
    expect(profile.modified).toBe(false);
    expect((await ctx.store.get("profile/desk"))?.body).toEqual(shippedProfile("desk"));
    await expect(op("profiles.reset", { profileId: "own" })).rejects.toMatchObject({ code: "refused" });
  });

  it("deletes own profiles only, moving the active one in the same commit", async () => {
    const { op, ctx } = run(stored("own", "Own"));
    await op("profiles.activate", { profileId: "Own" });
    expect((await ctx.store.get<Prefs>("prefs"))?.body.activeProfileId).toBe("own");
    const result = await op("profiles.delete", { profileId: "own" });
    expect(result).toMatchObject({ deletedId: "own", profile: { id: "workbench", active: true } });
    expect(ctx.changes.at(-1)?.ids).toEqual(["prefs", "profile/own"]);
    expect(await ctx.store.get("profile/own")).toBeNull();
    await expect(op("profiles.delete", { profileId: "desk" })).rejects.toMatchObject({ code: "refused" });
  });

  it("leaves prefs alone when deleting an inactive profile or activating the active one", async () => {
    const { op, ctx } = run(stored("own", "Own"));
    await op("profiles.activate", { profileId: "workbench" });
    expect(ctx.changes).toHaveLength(0);
    await op("profiles.delete", { profileId: "own" });
    expect(ctx.changes.map((change) => change.ids)).toEqual([["profile/own"]]);
  });

  it("changes a subset of the follow settings within the limits", async () => {
    const { op } = run();
    const { profile } = await op("profiles.setFollow", { mode: "Locked", distance: 1.23456 });
    expect(profile.follow).toEqual({ ...shippedProfile("workbench").follow, mode: "Locked", distance: 1.235 });
    await expect(op("profiles.setFollow", { scale: 5 })).rejects.toMatchObject({ code: "invalid" });
  });

  it("refuses a theme that does not exist", async () => {
    const { op } = run();
    await expect(op("profiles.setTheme", { themeId: "nope" })).rejects.toMatchObject({ code: "invalid" });
  });
});
