import { describe, expect, it } from "vitest";
import { dropCommand, needsFit, stillHeld } from "../../../renderer/screens/profiles/dropModel";
import type { GroupView, WidgetView } from "../../../renderer/screens/profiles/groups";
import type { DragSource, DropTarget } from "../../../renderer/screens/profiles/types";

const groups: GroupView[] = [
  { id: "a", section: "Left", widgets: [] },
  { id: "b", section: "Left", widgets: [] },
];
const widget: DragSource = { kind: "widget", widget: "clock", options: {}, groupId: "a", index: 0, section: "Left" };
const group: DragSource = { kind: "group", groupId: "a", section: "Left" };
const onSection = (section: "Left" | "Right"): DropTarget => ({ kind: "section", section });
const onCard = (groupId: string, index: number, section: "Left" | "Right" = "Left"): DropTarget =>
  ({ kind: "card", section, groupId, index });
const run = (source: DragSource, target: DropTarget) => dropCommand("p", source, target, groups);
const at = { profileId: "p", groupId: "a" };

describe("dropCommand", () => {
  it("adds from the palette, over a section or a card", () => {
    for (const target of [onSection("Right"), onCard("x", 0, "Right")]) {
      expect(run({ kind: "palette", widget: "clock" }, target))
        .toEqual({ name: "profiles.addWidget", input: { profileId: "p", section: "Right", widget: "clock" } });
    }
  });
  it("moves a widget to a section or a group", () => {
    expect(run(widget, onSection("Right"))).toEqual({ name: "profiles.moveWidget", input: { ...at, index: 0, toSection: "Right" } });
    expect(run(widget, onCard("b", 0))).toEqual({ name: "profiles.moveWidget", input: { ...at, index: 0, toGroupId: "b" } });
  });
  it("reorders within a group", () => {
    expect(run(widget, onCard("a", 2))).toEqual({ name: "profiles.reorderWidget", input: { ...at, index: 0, delta: 2 } });
  });
  it("does nothing when let go where it was", () => {
    expect(run(widget, onCard("a", 0))).toBeNull();
    expect(run(widget, onSection("Left"))).toBeNull();
    expect(run(group, onSection("Left"))).toBeNull();
    expect(run(group, onCard("a", 1))).toBeNull();
  });
  it("moves and reorders a group", () => {
    expect(run(group, onSection("Right"))).toEqual({ name: "profiles.moveGroup", input: { ...at, section: "Right" } });
    expect(run(group, onCard("b", 0))).toEqual({ name: "profiles.reorderGroup", input: { ...at, delta: 1 } });
  });
  it("asks about room only for a new section", () => {
    expect(needsFit(widget, onSection("Left"))).toBe(false);
    expect(needsFit(widget, onSection("Right"))).toBe(true);
    expect(needsFit({ kind: "palette", widget: "clock" }, onSection("Left"))).toBe(true);
  });
});

describe("stillHeld", () => {
  const card = (index: number, name: string, list: string): WidgetView =>
    ({ groupId: "a", index, widget: name, options: { list }, section: "Left", shown: "placed" });
  const held: DragSource = { kind: "widget", widget: "notes", options: { list: "x" }, groupId: "a", index: 0, section: "Left" };
  const holding = (...widgets: WidgetView[]): GroupView[] => [{ id: "a", section: "Left", widgets }];

  it("is true while the same widget is at its place", () => {
    expect(stillHeld(held, holding(card(0, "notes", "x")))).toBe(true);
  });
  it("is false once a sync put another one there", () => {
    expect(stillHeld(held, holding(card(0, "notes", "y")))).toBe(false);
    expect(stillHeld(held, holding(card(0, "clock", "x")))).toBe(false);
    expect(stillHeld(held, holding())).toBe(false);
    expect(stillHeld(held, [])).toBe(false);
  });
  it("checks that a held group is still in its section", () => {
    expect(stillHeld(group, groups)).toBe(true);
    expect(stillHeld(group, [{ id: "a", section: "Right", widgets: [] }])).toBe(false);
  });
  it("always holds a widget from the palette", () => {
    expect(stillHeld({ kind: "palette", widget: "clock" }, [])).toBe(true);
  });
});
