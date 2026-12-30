import { describe, expect, it } from "vitest";
import { findLine, reconcile, storedIndex, toRow, type Row } from "../../../renderer/screens/notes/rows.ts";

const line = (text: string, done = false, isCheckbox = true) => ({ text, isCheckbox, done });
const rows = (...texts: string[]): Row[] => texts.map((text) => toRow(line(text), text));
let n = 0;
const newKey = () => `new${++n}`;
const keys = (list: readonly Row[]) => list.map((row) => row.key);

describe("reconcile", () => {
  it("returns the same rows when nothing differs", () => {
    const before = rows("a", "b");
    expect(reconcile(before, [line("a"), line("b")], newKey)).toBe(before);
  });
  it("keeps keys through a tick, an insert above, a move and an edit in place", () => {
    expect(reconcile(rows("a", "b"), [line("a", true), line("b")], newKey)[0]).toMatchObject({ key: "a", done: true });
    expect(keys(reconcile(rows("a", "b"), [line("x"), line("a"), line("b")], newKey))).toEqual([expect.stringMatching("new"), "a", "b"]);
    expect(keys(reconcile(rows("a", "b", "c"), [line("c"), line("a"), line("b")], newKey))).toEqual(["c", "a", "b"]);
    expect(keys(reconcile(rows("a", "b", "c"), [line("a"), line("B!"), line("c")], newKey))).toEqual(["a", "b", "c"]);
  });
  it("keeps the blank line being started after the line it followed", () => {
    const before = rows("a", "b");
    before.splice(1, 0, { key: "p", ...line(""), saved: false });
    expect(keys(reconcile(before, [line("z"), line("a"), line("b")], newKey)).slice(1)).toEqual(["a", "p", "b"]);
  });
});

it("counts stored rows and finds a line that has shifted", () => {
  const list = rows("a", "b");
  list.splice(1, 0, { key: "p", ...line(""), saved: false });
  expect(storedIndex(list, "b")).toBe(1);
  expect(findLine([line("x"), line("a"), line("b")], line("b"), 1)).toBe(2);
  expect(findLine([line("a"), line("b"), line("a")], line("a"), 2)).toBe(2);
  expect(findLine([line("a")], line("gone"), 0)).toBe(-1);
});

describe("finding a line that shares its text", () => {
  it("never takes a line with another done state", () => {
    expect(findLine([line("Pack", true)], line("Pack"), 0)).toBe(-1);
    expect(findLine([line("Pack"), line("Pack", true)], line("Pack", true), 0)).toBe(1);
  });
  it("gives up when several match and none is where it was", () => {
    expect(findLine([line("x"), line("a"), line("a")], line("a"), 0)).toBe(-1);
    expect(findLine([line("a"), line("a")], line("a"), 1)).toBe(1);
  });
  it("follows a tick made elsewhere only for a line with no twin", () => {
    expect(findLine([line("x"), line("a", true)], line("a"), 0, true)).toBe(1);
    expect(findLine([line("a", true), line("a", true)], line("a"), 0, true)).toBe(-1);
    expect(findLine([line("a", true)], line("a"), 0, false)).toBe(-1);
  });
});
