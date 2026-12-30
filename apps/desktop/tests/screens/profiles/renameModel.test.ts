import { describe, expect, it } from "vitest";
import { nameToSave } from "../../../renderer/screens/profiles/renameModel";

describe("nameToSave", () => {
  it("sends a changed name, trimmed", () => {
    expect(nameToSave("Work", " Play ")).toBe("Play");
  });
  it("sends nothing when nothing was typed or the name is the same", () => {
    expect(nameToSave("Work", null)).toBeNull();
    expect(nameToSave("Work", "Work ")).toBeNull();
  });
  it("never sends a blank name", () => {
    expect(nameToSave("Work", "")).toBeNull();
    expect(nameToSave("Work", "   ")).toBeNull();
  });
});
