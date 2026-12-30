import { describe, expect, it } from "vitest";
import { UNSET, optionControl, optionInput } from "../../../renderer/screens/profiles/optionControl";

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
