import { describe, expect, it } from "vitest";
import { noticeTitles } from "../renderer/screens/settings/noticeTitles";
import { actionFor, nextMode, resolveRoute } from "../renderer/shell/shellModel";

const screens = [{ id: "headset" }, { id: "notes" }];

describe("resolveRoute", () => {
  it("keeps a known screen and its item; an unknown one goes to the first", () => {
    expect(resolveRoute("notes", "abc", screens)).toEqual({ screen: "notes", itemId: "abc" });
    expect(resolveRoute("gone", "abc", screens)).toEqual({ screen: "headset", itemId: null });
  });
});

describe("actionFor", () => {
  it("maps command ids, and ignores unknown ones", () => {
    expect(actionFor("go.notes")).toEqual({ type: "go", screen: "notes" });
    expect(actionFor("shell.settings")).toEqual({ type: "go", screen: "settings" });
    expect(actionFor("shell.palette")).toEqual({ type: "palette" });
    expect(actionFor("nope.nope")).toBeNull();
  });
  it("cycles the mode through all three", () => {
    expect(nextMode(nextMode(nextMode("dark")))).toBe("dark");
  });
});

describe("noticeTitles", () => {
  it("returns the second-level headings", () => {
    expect(noticeTitles("# Top\n## React\ntext\n## dnd kit  \n### no")).toEqual(["React", "dnd kit"]);
  });
});
