import { describe, expect, it } from "vitest";
import { lengthHint, listCount, nameProblem } from "../../../renderer/screens/notes/counts.ts";
import { lineAction, type KeyPress } from "../../../renderer/screens/notes/lineKeys.ts";
import { pasteNotice, planPaste } from "../../../renderer/screens/notes/paste.ts";

const press = (key: string, more: Partial<KeyPress> = {}): KeyPress =>
  ({ key, altKey: false, ctrlKey: false, metaKey: false, shiftKey: false, repeat: false, isComposing: false, ...more });

describe("lineAction", () => {
  it("maps the outliner keys", () => {
    expect(lineAction(press("Enter"), false)).toBe("insert");
    expect(lineAction(press("Enter", { ctrlKey: true }), false)).toBe("tick");
    expect(lineAction(press("ArrowUp"), false)).toBe("up");
    expect(lineAction(press("ArrowDown", { altKey: true }), false)).toBe("move-down");
    expect(lineAction(press("Backspace"), true)).toBe("remove");
  });
  it("leaves the rest to the field", () => {
    expect(lineAction(press("Backspace"), false)).toBeNull();
    expect(lineAction(press("Backspace", { repeat: true }), true)).toBeNull();
    expect(lineAction(press("Enter"), true)).toBeNull();
    expect(lineAction(press("Enter", { isComposing: true }), false)).toBeNull();
    expect(lineAction(press("ArrowUp", { shiftKey: true }), false)).toBeNull();
    expect(lineAction(press("a"), false)).toBeNull();
  });
});

describe("planPaste", () => {
  const at = (before = "", after = "", room = 5) => ({ before, after, room, maxLength: 10 });
  it("leaves text without a line break alone", () => {
    expect(planPaste("abc", at())).toBeNull();
  });
  it("splits around the cursor and skips blank lines", () => {
    expect(planPaste("one\r\n\n two \nthree", at("A ", " z"))).toEqual(
      { head: "A one", rest: ["two", "three z"], line: 2, caret: 5, dropped: 0, shortened: 0 });
  });
  it("says what did not fit, and keeps the line's own text", () => {
    const plan = planPaste("a\nb\nc\nd", at("", "tail", 1))!;
    expect([plan.head, ...plan.rest]).toEqual(["a", "btail"]);
    expect(plan.dropped).toBe(2);
    expect(pasteNotice(plan, 30, 10)).toBe("2 lines were left out: a list holds 30 lines.");
    const full = planPaste("abcdefghij\nb", at("", "tail", 0))!;
    expect(full).toMatchObject({ head: "abcdeftail", caret: 6, dropped: 1, shortened: 1 });
  });
  it("gives the text after the cursor its own line when it does not fit", () => {
    expect(planPaste("x\n123456789", at("", "tail"))).toMatchObject({ head: "x", rest: ["123456789", "tail"], line: 1, caret: 9 });
  });
});

it("counts and names", () => {
  const box = (done: boolean) => ({ text: "a", isCheckbox: true, done });
  expect(listCount([box(true), box(false)])).toBe("1/2 done");
  expect(listCount([{ text: "a", isCheckbox: false, done: false }])).toBe("1 line");
  expect(lengthHint(7, 10)).toBeNull();
  expect(lengthHint(8, 10)).toBe("8/10");
  const lists = [{ id: "a", name: "Bench" }];
  expect(nameProblem(" bench ", "b", lists, 24)).toContain("already");
  expect(nameProblem("bench", "a", lists, 24)).toBeNull();
  expect(nameProblem("  ", "a", lists, 24)).toContain("needs");
});
