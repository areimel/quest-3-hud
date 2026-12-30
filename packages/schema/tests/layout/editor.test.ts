// Cases of ProfileEditorTests.cs. The C# fakes its widget sizes; here real widgets are
// picked that give the same outcome.
import { describe, expect, it } from "vitest";
import { editorReasons as reasons } from "../../src/contract.ts";
import { cleanProfile, defaultProfile } from "../../src/documents/profile.ts";
import type { Profile, WidgetGroup } from "../../src/documents/profile.ts";
import * as editor from "../../src/layout/editor.ts";
import type { EditResult } from "../../src/layout/editor.ts";

function group(id: string, section: WidgetGroup["section"], ...ids: string[]): WidgetGroup {
  return { id, section, widgets: ids.map((widget) => ({ widget, options: {} })) };
}

function deepFreeze<T>(value: T): T {
  if (value && typeof value === "object") Object.values(value).forEach(deepFreeze);
  return Object.freeze(value);
}

/** Group "a" (clock, notes) top left, group "b" (battery) top right; frozen against mutation. */
function sample(...more: WidgetGroup[]): Profile {
  const groups = [group("a", "TopLeft", "clock", "notes"), group("b", "TopRight", "battery"), ...more];
  return deepFreeze({ ...defaultProfile("p", "P"), groups });
}

function made(result: EditResult): Profile {
  if (!result.ok) throw new Error(result.reason);
  // Whatever the editor makes, cleaning leaves as it is.
  expect(cleanProfile(result.profile)).toEqual(result.profile);
  return result.profile;
}

const shape = (profile: Profile) =>
  profile.groups.map((g) => [g.id, g.section, ...g.widgets.map((w) => w.widget)]);
const refusal = (reason: string) => ({ ok: false, reason });

describe("edits", () => {
  it("moveGroup moves all its widgets to the end", () => {
    expect(shape(made(editor.moveGroup(sample(), { groupId: "a", target: "Left" })))).toEqual([
      ["b", "TopRight", "battery"],
      ["a", "Left", "clock", "notes"],
    ]);
  });

  it("moveWidget removes an emptied source", () => {
    const result = editor.moveWidget(sample(), { groupId: "b", index: 0, targetGroupId: "a" });
    expect(result).toEqual(refusal(reasons.NoRoom));
    const moved = editor.moveWidget(sample(), { groupId: "a", index: 0, targetGroupId: "b" });
    expect(shape(made(moved))).toEqual([["a", "TopLeft", "notes"], ["b", "TopRight", "battery", "clock"]]);
    const last = sample(group("c", "Left", "clock"));
    const emptied = editor.moveWidget(last, { groupId: "c", index: 0, targetGroupId: "b" });
    expect(shape(made(emptied))).toEqual([["a", "TopLeft", "clock", "notes"], ["b", "TopRight", "battery", "clock"]]);
  });

  it("moveWidgetToSection makes a new group with a free id", () => {
    const result = editor.moveWidgetToSection(sample(), { groupId: "a", index: 1, target: "Left" });
    expect(shape(made(result))).toEqual([
      ["a", "TopLeft", "clock"],
      ["b", "TopRight", "battery"],
      ["g-left", "Left", "notes"],
    ]);
    const taken = { ...sample(), unplaced: [{ id: "g-left", section: "Middle", widgets: [{ widget: "clock", options: {} }] }] };
    const next = made(editor.moveWidgetToSection(taken, { groupId: "a", index: 1, target: "Left" }));
    expect(next.groups[2]!.id).toBe("g-left-2");
  });

  it("addWidget appends to the last group or creates one", () => {
    let profile = made(editor.addWidget(sample(), { section: "TopRight", widgetId: "clock" }));
    profile = made(editor.addWidget(profile, { section: "Right", widgetId: "clock" }));
    expect(shape(profile)).toEqual([
      ["a", "TopLeft", "clock", "notes"],
      ["b", "TopRight", "battery", "clock"],
      ["g-right", "Right", "clock"],
    ]);
  });

  it("reorder only shuffles the groups of that section", () => {
    const result = editor.reorder(sample(group("c", "TopLeft", "timers")), { groupId: "c", delta: -1 });
    expect(made(result).groups.map((g) => g.id)).toEqual(["c", "b", "a"]);
  });

  it("reorders, merges and removes", () => {
    let profile = made(editor.reorderWidget(sample(), { groupId: "a", index: 0, delta: 5 }));
    expect(profile.groups[0]!.widgets[0]!.widget).toBe("notes");
    profile = made(editor.removeWidget(profile, { groupId: "a", index: 0 }));
    profile = made(editor.mergeGroups(profile, { sourceGroupId: "b", targetGroupId: "a" }));
    expect(shape(profile)).toEqual([["a", "TopLeft", "clock", "battery"]]);
    expect(made(editor.removeGroup(profile, { groupId: "a" })).groups).toEqual([]);
  });

  it("removing the last widget removes the group", () => {
    expect(made(editor.removeWidget(sample(), { groupId: "b", index: 0 })).groups.map((g) => g.id)).toEqual(["a"]);
  });

  it("unknown residents take no room", () => {
    const profile = sample(group("c", "Left", "hologram", "hologram"));
    made(editor.addWidget(profile, { section: "Left", widgetId: "timers" }));
  });
});

describe("refusals", () => {
  const p = sample();
  const full = sample(group("c", "Left", "timers"));
  it.each([
    ["unsupported form", editor.moveGroup(p, { groupId: "a", target: "TopCenter" }), reasons.CannotGoThere],
    ["overflow", editor.moveGroup(full, { groupId: "a", target: "Left" }), reasons.NoRoom],
    ["centre", editor.moveGroup(p, { groupId: "a", target: "Centre" }), reasons.KeptClear],
    ["add to centre", editor.addWidget(p, { section: "Centre", widgetId: "clock" }), reasons.KeptClear],
    ["no group", editor.moveGroup(p, { groupId: "zz", target: "Left" }), reasons.NoSuchGroup],
    ["same section", editor.moveGroup(p, { groupId: "a", target: "TopLeft" }), reasons.AlreadyThere],
    ["no widget", editor.moveWidget(p, { groupId: "a", index: 5, targetGroupId: "b" }), reasons.NoSuchWidget],
    ["same group", editor.moveWidget(p, { groupId: "a", index: 0, targetGroupId: "a" }), reasons.AlreadyThere],
    ["lone widget stays", editor.moveWidgetToSection(p, { groupId: "b", index: 0, target: "TopRight" }), reasons.AlreadyThere],
    ["no room alone", editor.moveWidgetToSection(full, { groupId: "a", index: 0, target: "Left" }), reasons.NoRoom],
    ["unknown widget", editor.addWidget(p, { section: "Left", widgetId: "hologram" }), reasons.CannotGoThere],
    ["empty widget", editor.addWidget(p, { section: "Left", widgetId: "" }), reasons.CannotGoThere],
    ["add overflow", editor.addWidget(full, { section: "Left", widgetId: "clock" }), reasons.NoRoom],
    ["merge self", editor.mergeGroups(p, { sourceGroupId: "a", targetGroupId: "a" }), reasons.AlreadyThere],
    ["merge overflow", editor.mergeGroups(full, { sourceGroupId: "c", targetGroupId: "a" }), reasons.NoRoom],
    ["group at end", editor.reorder(p, { groupId: "a", delta: 1 }), reasons.CannotMoveFurther],
    ["widget at start", editor.reorderWidget(p, { groupId: "a", index: 0, delta: -1 }), reasons.CannotMoveFurther],
    ["remove missing", editor.removeWidget(p, { groupId: "a", index: -1 }), reasons.NoSuchWidget],
    ["remove no group", editor.removeGroup(p, { groupId: "zz" }), reasons.NoSuchGroup],
  ])("%s", (_name, result, reason) => expect(result).toEqual(refusal(reason)));

  it("refuses more widgets in a group than the wire format holds", () => {
    const crowded = sample(group("c", "Left", ...Array<string>(8).fill("hologram")));
    expect(editor.addWidget(crowded, { section: "Left", widgetId: "clock" })).toEqual(refusal(reasons.NoRoom));
  });
});

describe("dry runs", () => {
  it("answer without editing", () => {
    const p = sample();
    expect(editor.canHold(p, "Left", "notes")).toEqual({ ok: true });
    expect(editor.canHold(p, "Left", "heading")).toEqual(refusal(reasons.CannotGoThere));
    expect(editor.canHoldGroup(p, "Left", "a")).toEqual({ ok: true });
    // Clock over notes is taller than a corner, though a hand-made profile may hold it.
    expect(editor.canHoldGroup(p, "TopLeft", "a")).toEqual(refusal(reasons.NoRoom));
    expect(editor.canHoldGroup(p, "Centre", "a")).toEqual(refusal(reasons.KeptClear));
    expect(editor.canHoldGroup(p, "Left", "zz")).toEqual(refusal(reasons.NoSuchGroup));
  });
});

describe("setWidgetOption", () => {
  const p = sample(group("c", "Right", "timers"));
  const set = (groupId: string, index: number, key: string, value: string) =>
    editor.setWidgetOption(p, { groupId, index, key, value });
  const options = (profile: Profile, id: string, index = 0) =>
    profile.groups.find((g) => g.id === id)!.widgets[index]!.options;

  it("sets and removes synced options", () => {
    expect(options(made(set("a", 1, "list", "Bench")), "a", 1)).toEqual({ list: "Bench" });
    const timed = made(set("c", 0, "mode", "Pomodoro"));
    expect(options(timed, "c")).toEqual({ mode: "Pomodoro" });
    const cleared = editor.setWidgetOption(timed, { groupId: "c", index: 0, key: "mode", value: "" });
    expect(options(made(cleared), "c")).toEqual({});
  });

  it("refuses what the widget does not offer", () => {
    expect(set("a", 1, "page", "2")).toEqual(refusal(editor.OPTION_NOT_SETTABLE));
    expect(set("a", 0, "list", "Bench")).toEqual(refusal(editor.OPTION_NOT_SETTABLE));
    expect(set("a", 0, "constructor", "x")).toEqual(refusal(editor.OPTION_NOT_SETTABLE));
    expect(set("c", 0, "mode", "pomodoro")).toEqual(refusal(editor.OPTION_VALUE_NOT_ALLOWED));
    expect(set("a", 1, "list", "x".repeat(25))).toEqual(refusal(editor.OPTION_VALUE_NOT_ALLOWED));
    expect(set("a", 1, "list", "two\nlines")).toEqual(refusal(editor.OPTION_VALUE_NOT_ALLOWED));
    expect(set("zz", 0, "list", "x")).toEqual(refusal(reasons.NoSuchGroup));
    expect(set("a", 9, "list", "x")).toEqual(refusal(reasons.NoSuchWidget));
  });

  it("takes some of the values of a multiple choice, comma-separated", () => {
    const monitor = sample(group("r", "Right", "resources"));
    const show = (value: string) => editor.setWidgetOption(monitor, { groupId: "r", index: 0, key: "show", value });
    for (const value of ["cpu", "ram,cpu", "cpu,gpu,ram,temperature,storage,download,upload"]) {
      expect(options(made(show(value)), "r")).toEqual({ show: value });
    }
    for (const value of ["cpu,cpu", "cpu, gpu", "cpu,", ",", "fan", "cpu,fan", "CPU"]) {
      expect(show(value)).toEqual(refusal(editor.OPTION_VALUE_NOT_ALLOWED));
    }
    const shown = made(show("cpu"));
    const cleared = editor.setWidgetOption(shown, { groupId: "r", index: 0, key: "show", value: "" });
    expect(options(made(cleared), "r")).toEqual({});
  });
});
