import { describe, expect, it } from "vitest";
import type { GroupView } from "../../../renderer/screens/profiles/groups";
import { UNSET, canSaveOption, optionControl, optionInput } from "../../../renderer/screens/profiles/optionControl";

const list = { key: "list", values: ["Bench"], meaning: "" };

describe("option controls", () => {
  it("is a select when the values are known", () => {
    expect(optionControl(list, undefined)).toMatchObject({ kind: "select", value: UNSET });
    expect(optionControl(list, "Bench")).toMatchObject({ kind: "select", value: "Bench" });
  });
  it("keeps a value that is no longer offered", () => {
    const control = optionControl(list, "Gone");
    expect(control.kind === "select" && control.choices.at(-1)).toEqual({ value: "Gone", label: "Gone (missing)" });
  });
  it("is a text field otherwise", () => {
    expect(optionControl({ key: "x", meaning: "" }, "a")).toEqual({ kind: "text", value: "a" });
  });
  it("sends empty to remove", () => {
    expect(optionInput(UNSET)).toBe("");
    expect(optionInput("Bench")).toBe("Bench");
  });
});

describe("canSaveOption", () => {
  const view = (title: string, list = "Bench", widget = "notes") =>
    ({ groupId: "a", index: 0, widget, options: { title, list }, section: "Left" as const, shown: "placed" as const });
  const holding = (first: ReturnType<typeof view>): GroupView[] => [{ id: "a", section: "Left", widgets: [first] }];
  const started = view("old");

  it("saves onto the widget the text was typed for", () => {
    expect(canSaveOption(started, holding(view("old")), "title", [])).toBe(true);
  });
  it("accepts the change an earlier save of ours made", () => {
    expect(canSaveOption(started, holding(view("ol")), "title", ["ol"])).toBe(true);
  });
  it("refuses when another widget is at that place now", () => {
    expect(canSaveOption(started, holding(view("other")), "title", [])).toBe(false);
    expect(canSaveOption(started, holding(view("old", "Shop")), "title", [])).toBe(false);
    expect(canSaveOption(started, holding(view("old", "Bench", "clock")), "title", [])).toBe(false);
    expect(canSaveOption(started, [], "title", [])).toBe(false);
  });
});
