import { editorReasons } from "@quest3hud/schema/contract";
import { defaultDocuments } from "@quest3hud/schema/documents/kinds";
import { arrangeSection } from "@quest3hud/schema/layout/flow";
import type { Profile } from "@quest3hud/schema/documents/profile";
import { defaultProfile } from "@quest3hud/schema/documents/profile";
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

const placement = (widget: string) => ({ widget, options: {} });

/** An active-by-name profile "Bench test": two groups on the left, one top right. */
const mine: Profile = {
  ...defaultProfile("mine", "Mine"),
  groups: [
    { id: "a", section: "TopRight", widgets: [placement("clock")] },
    { id: "b", section: "Left", widgets: [placement("notes")] },
    { id: "c", section: "TopLeft", widgets: [placement("battery")] },
  ],
};

function setup() {
  const { ctx, op } = run({ "profile/mine": mine });
  const edit = (name: string, input: object) => op(`profiles.${name}`, { profileId: "mine", ...input });
  const body = async () => (await ctx.store.get<Profile>("profile/mine"))!.body;
  return { ctx, op, edit, body };
}

const refusal = (reason: string) => ({ code: "refused", message: reason });
const ids = (profile: Profile, section: string) =>
  profile.groups.filter((g) => g.section === section).map((g) => [g.id, g.widgets.map((w) => w.widget)]);

describe("adding and removing", () => {
  it("adds a widget and returns a layout matching arrangeSection", async () => {
    const { edit, body } = setup();
    const result = await edit("addWidget", { section: "TopLeft", widget: "Battery" });
    const shown = result.layout.sections.find((s: any) => s.id === "TopLeft");
    const expected = arrangeSection("TopLeft", (await body()).groups).placed;
    expect(shown.placed.map((p: any) => p.rect)).toEqual(expected.map((p) => p.rect));
    expect(shown.placed.map((p: any) => p.widget)).toEqual(["battery", "battery"]);
    expect(result.profile.widgetCount).toBe(4);
  });

  it("applies options in the same commit, storing the list's own name", async () => {
    const { ctx, edit, body } = setup();
    await edit("addWidget", { section: "Right", widget: "notes", options: { list: "BENCH" } });
    expect((await body()).groups.at(-1)!.widgets[0]!.options).toEqual({ list: "Bench" });
    expect(ctx.changes).toHaveLength(1);
  });

  it("takes a comma-separated list for a multiple option", async () => {
    const { edit, body } = setup();
    await edit("addWidget", { section: "Right", widget: "resources", options: { skin: "Dials", show: "cpu,ram" } });
    const added = (await body()).groups.at(-1)!;
    expect(added.widgets[0]!.options).toEqual({ skin: "Dials", show: "cpu,ram" });
    await expect(
      edit("setWidgetOption", { groupId: added.id, index: 0, key: "show", value: "cpu, ram" }),
    ).rejects.toMatchObject({ code: "refused" });
  });

  it("adds nothing when an option is refused", async () => {
    const { ctx, edit } = setup();
    const add = (options: Record<string, string>) =>
      edit("addWidget", { section: "Right", widget: "notes", options });
    await expect(add({ list: "Nothing" })).rejects.toMatchObject(
      refusal('There is no notes list called "Nothing".'),
    );
    await expect(add({ page: "2" })).rejects.toMatchObject({ code: "refused" });
    expect(ctx.changes).toHaveLength(0);
  });

  it("refuses the centre, a full section and a widget with no form there", async () => {
    const { edit } = setup();
    await expect(edit("addWidget", { section: "Centre", widget: "clock" })).rejects.toMatchObject(
      refusal(editorReasons.KeptClear),
    );
    await expect(edit("addWidget", { section: "Left", widget: "heading" })).rejects.toMatchObject(
      refusal(editorReasons.CannotGoThere),
    );
    await expect(edit("addWidget", { section: "TopLeft", widget: "notes" })).rejects.toMatchObject(
      refusal(editorReasons.NoRoom),
    );
  });

  it("removes a widget and a group", async () => {
    const { edit, body } = setup();
    await edit("removeWidget", { groupId: "a", index: 0 });
    await edit("removeGroup", { groupId: "b" });
    expect((await body()).groups.map((g) => g.id)).toEqual(["c"]);
    await expect(edit("removeWidget", { groupId: "c", index: 3 })).rejects.toMatchObject(
      refusal(editorReasons.NoSuchWidget),
    );
    await expect(edit("removeGroup", { groupId: "a" })).rejects.toMatchObject(
      refusal(editorReasons.NoSuchGroup),
    );
  });
});

describe("moving", () => {
  it("moves a widget to a group or a section, and reorders it", async () => {
    const { edit, body } = setup();
    await edit("moveWidget", { groupId: "a", index: 0, toGroupId: "c" });
    expect(ids(await body(), "TopLeft")).toEqual([["c", ["battery", "clock"]]]);
    await edit("reorderWidget", { groupId: "c", index: 1, delta: -1 });
    expect(ids(await body(), "TopLeft")).toEqual([["c", ["clock", "battery"]]]);
    await edit("moveWidget", { groupId: "c", index: 0, toSection: "TopRight" });
    expect(ids(await body(), "TopRight")).toEqual([["g-topright", ["clock"]]]);
    await expect(edit("reorderWidget", { groupId: "c", index: 0, delta: 1 })).rejects.toMatchObject(
      refusal(editorReasons.CannotMoveFurther),
    );
    await expect(edit("moveWidget", { groupId: "c", index: 0, toSection: "Centre" })).rejects.toMatchObject(
      refusal(editorReasons.KeptClear),
    );
  });

  it("needs exactly one destination", async () => {
    const { edit } = setup();
    for (const where of [{}, { toGroupId: "c", toSection: "Left" }]) {
      await expect(edit("moveWidget", { groupId: "a", index: 0, ...where })).rejects.toMatchObject({
        code: "invalid",
      });
    }
  });

  it("moves, reorders and merges groups", async () => {
    const { edit, body } = setup();
    await edit("moveGroup", { groupId: "a", section: "TopLeft" });
    expect(ids(await body(), "TopLeft").map(([id]) => id)).toEqual(["c", "a"]);
    await edit("reorderGroup", { groupId: "a", delta: -1 });
    expect(ids(await body(), "TopLeft").map(([id]) => id)).toEqual(["a", "c"]);
    await edit("mergeGroups", { sourceGroupId: "c", targetGroupId: "a" });
    expect(ids(await body(), "TopLeft")).toEqual([["a", ["clock", "battery"]]]);

    await expect(edit("moveGroup", { groupId: "a", section: "TopLeft" })).rejects.toMatchObject(
      refusal(editorReasons.AlreadyThere),
    );
    await expect(edit("reorderGroup", { groupId: "a", delta: 1 })).rejects.toMatchObject(
      refusal(editorReasons.CannotMoveFurther),
    );
    await expect(edit("mergeGroups", { sourceGroupId: "a", targetGroupId: "a" })).rejects.toMatchObject(
      refusal(editorReasons.AlreadyThere),
    );
  });
});

describe("options and fit", () => {
  it("sets, removes and validates an option", async () => {
    const { edit, body } = setup();
    const set = (value: string) =>
      edit("setWidgetOption", { groupId: "b", index: 0, key: "list", value });
    await set("to-do");
    expect((await body()).groups[1]!.widgets[0]!.options).toEqual({ list: "To-do" });
    await set("");
    expect((await body()).groups[1]!.widgets[0]!.options).toEqual({});
    await expect(set("none")).rejects.toMatchObject({ code: "refused" });
    await expect(
      edit("setWidgetOption", { groupId: "a", index: 0, key: "mode", value: "Pomodoro" }),
    ).rejects.toMatchObject({ code: "refused" });
  });

  it("checks fit without changing anything", async () => {
    const { ctx, edit } = setup();
    expect(await edit("checkFit", { section: "Right", widget: "NOTES" })).toEqual({
      profileId: "mine",
      section: "Right",
      fits: true,
      reason: null,
    });
    expect(await edit("checkFit", { section: "TopLeft", groupId: "b" })).toMatchObject({
      fits: false,
      reason: editorReasons.NoRoom,
    });
    await expect(edit("checkFit", { section: "Right" })).rejects.toMatchObject({ code: "invalid" });
    expect(ctx.changes).toHaveLength(0);
  });

  it("edits the active profile when none is named, storing a shipped one", async () => {
    const { ctx, op } = setup();
    const result = await op("profiles.removeGroup", { groupId: "g-left" });
    expect(result.profile).toMatchObject({ id: "workbench", modified: true });
    expect(ctx.changes.map((change) => change.ids)).toEqual([["profile/workbench"]]);
  });
});
