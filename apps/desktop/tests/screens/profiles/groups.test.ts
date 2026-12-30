import { defaultProfile } from "@quest3hud/schema/documents/profile";
import { SECTION_IDS } from "@quest3hud/schema/contract";
import { arrangeSection } from "@quest3hud/schema/layout/flow";
import { describe, expect, it } from "vitest";
import { groupsOf, selectedGroup, selectedWidget } from "../../../renderer/screens/profiles/groups";
import type { Layout } from "../../../renderer/screens/profiles/types";

const profile = defaultProfile("p", "P");
profile.groups = [{ id: "a", section: "TopLeft", widgets: [{ widget: "heading", options: {} }, { widget: "clock", options: {} }] }];
const layout = {
  sections: SECTION_IDS.map((id) => {
    const { placed, overflow, unsupported } = arrangeSection(id, profile.groups);
    const flat = (r: (typeof overflow)[number]) => ({ groupId: r.groupId, index: r.index, ...r.placement });
    return { id, placed: placed.map((p) => ({ ...flat(p), rect: p.rect })), overflow: overflow.map(flat), unsupported: unsupported.map(flat) };
  }),
} as unknown as Layout;

describe("groups from the layout", () => {
  const groups = groupsOf(layout);
  it("keeps widgets in order, hidden ones included", () => {
    expect(groups).toHaveLength(1);
    expect(groups[0]!.widgets.map((w) => [w.widget, w.shown])).toEqual([["heading", "unsupported"], ["clock", "placed"]]);
  });
  it("drops a selection whose place now holds something else", () => {
    expect(selectedWidget(groups, { kind: "widget", groupId: "a", index: 1, widget: "clock" })?.widget).toBe("clock");
    expect(selectedWidget(groups, { kind: "widget", groupId: "a", index: 0, widget: "clock" })).toBeNull();
    expect(selectedGroup(groups, { kind: "group", groupId: "a" })?.id).toBe("a");
  });
});
