import { describe, expect, it } from "vitest";
import type { GroupView, WidgetView } from "../../../renderer/screens/profiles/groups";
import { carrySelection, focusKeys } from "../../../renderer/screens/profiles/selectionModel";
import type { Command, Selection } from "../../../renderer/screens/profiles/types";

/** "clock:work" is a clock widget with one option. */
function group(id: string, ...names: string[]): GroupView {
  const widgets = names.map((name, index): WidgetView => {
    const [widget, list] = name.split(":");
    return { groupId: id, index, widget: widget!, options: list ? { list } : {}, section: "Left", shown: "placed" };
  });
  return { id, section: "Left", widgets };
}
const at = { profileId: "p", groupId: "a" };
const widget = (groupId: string, index: number, type: string): Selection => ({ kind: "widget", groupId, index, widget: type });
const whole = (groupId: string): Selection => ({ kind: "group", groupId });

const before = [group("a", "clock", "notes:x", "notes:y"), group("b", "battery")];

describe("carrySelection", () => {
  const reorder: Command = { name: "profiles.reorderWidget", input: { ...at, index: 1, delta: 1 } };
  const swapped = [group("a", "clock", "notes:y", "notes:x"), group("b", "battery")];

  it("follows a reordered widget", () => {
    expect(carrySelection(widget("a", 1, "notes"), reorder, before, swapped)).toEqual(widget("a", 2, "notes"));
  });
  it("follows the neighbour that was pushed aside", () => {
    expect(carrySelection(widget("a", 2, "notes"), reorder, before, swapped)).toEqual(widget("a", 1, "notes"));
  });
  it("lets go when the place holds another widget than expected", () => {
    const synced = [group("a", "clock", "notes:x", "notes:z"), group("b", "battery")];
    expect(carrySelection(widget("a", 1, "notes"), reorder, before, synced)).toBeNull();
  });
  it("follows a widget into another group", () => {
    const command: Command = { name: "profiles.moveWidget", input: { ...at, index: 0, toGroupId: "b" } };
    const after = [group("a", "notes:x", "notes:y"), group("b", "battery", "clock")];
    expect(carrySelection(widget("a", 0, "clock"), command, before, after)).toEqual(widget("b", 1, "clock"));
    expect(carrySelection(widget("a", 2, "notes"), command, before, after)).toEqual(widget("a", 1, "notes"));
  });
  it("follows a widget into its new group", () => {
    const command: Command = { name: "profiles.moveWidget", input: { ...at, index: 0, toSection: "Right" } };
    const after = [group("a", "notes:x", "notes:y"), group("b", "battery"), group("c", "clock")];
    expect(carrySelection(widget("a", 0, "clock"), command, before, after)).toEqual(widget("c", 0, "clock"));
  });
  it("selects the group of a removed widget, and shifts the ones after it", () => {
    const command: Command = { name: "profiles.removeWidget", input: { ...at, index: 0 } };
    const after = [group("a", "notes:x", "notes:y"), group("b", "battery")];
    expect(carrySelection(widget("a", 0, "clock"), command, before, after)).toEqual(whole("a"));
    expect(carrySelection(widget("a", 1, "notes"), command, before, after)).toEqual(widget("a", 0, "notes"));
  });
  it("keeps a moved group and follows a merged one", () => {
    const later: Command = { name: "profiles.reorderGroup", input: { ...at, delta: 1 } };
    expect(carrySelection(whole("a"), later, before, [before[1]!, before[0]!])).toEqual(whole("a"));
    const merge: Command = { name: "profiles.mergeGroups", input: { profileId: "p", sourceGroupId: "b", targetGroupId: "a" } };
    const after = [group("a", "clock", "notes:x", "notes:y", "battery")];
    expect(carrySelection(whole("b"), merge, before, after)).toEqual(whole("a"));
    expect(carrySelection(widget("b", 0, "battery"), merge, before, after)).toEqual(widget("a", 3, "battery"));
  });
  it("lets go of a removed group", () => {
    const command: Command = { name: "profiles.removeGroup", input: at };
    expect(carrySelection(whole("a"), command, before, [before[1]!])).toBeNull();
    expect(carrySelection(widget("a", 0, "clock"), command, before, [before[1]!])).toBeNull();
    expect(carrySelection(null, command, before, [before[1]!])).toBeNull();
  });
});

describe("focusKeys", () => {
  it("goes to the moved widget's controls", () => {
    const command: Command = { name: "profiles.reorderWidget", input: { ...at, index: 0, delta: 1 } };
    const after = [group("a", "notes:x", "clock", "notes:y"), group("b", "battery")];
    expect(focusKeys(command, before, after)).toEqual(["menu:a:1", "card:a:1"]);
  });
  it("goes to the neighbour of a removed widget, else to any widget", () => {
    const remove: Command = { name: "profiles.removeWidget", input: { ...at, index: 2 } };
    expect(focusKeys(remove, before, [group("a", "clock", "notes:x"), before[1]!])).toEqual(["menu:a:1", "card:a:1"]);
    const last: Command = { name: "profiles.removeWidget", input: { profileId: "p", groupId: "b", index: 0 } };
    expect(focusKeys(last, before, [before[0]!])).toEqual(["menu:a:0", "card:a:0"]);
  });
  it("stays on the group button used, or its opposite at the end", () => {
    const earlier: Command = { name: "profiles.reorderGroup", input: { ...at, delta: -1 } };
    expect(focusKeys(earlier, before, before)).toEqual(["group:earlier", "group:later"]);
  });
});
