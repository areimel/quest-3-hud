import { describe, expect, it } from "vitest";
import { reduceSelection, type Selection } from "../../../renderer/screens/assistant/selectionModel";

const start: Selection = { selected: null, view: 1 };

describe("chat selection", () => {
  it("applies a created chat to the view that started it, keeping the view", () => {
    expect(reduceSelection(start, { type: "created", threadId: "new", view: 1 })).toEqual({ selected: "new", view: 1 });
  });
  it("ignores a created chat once another one was picked", () => {
    const moved = reduceSelection(start, { type: "select", threadId: "other" });
    expect(reduceSelection(moved, { type: "created", threadId: "new", view: 1 })).toBe(moved);
  });
  it("starts a fresh view on every selection, also of the same chat", () => {
    expect(reduceSelection({ selected: "a", view: 1 }, { type: "select", threadId: "a" })).toEqual({ selected: "a", view: 2 });
  });
  it("takes the newest chat only while nothing is selected yet", () => {
    expect(reduceSelection({ selected: undefined, view: 0 }, { type: "newest", threadId: "a" })).toEqual({ selected: "a", view: 0 });
    expect(reduceSelection(start, { type: "newest", threadId: "a" })).toBe(start);
  });
});
