import { describe, expect, it } from "vitest";
import type { NoteLine } from "@quest3hud/schema/documents/notes";
import { createEditor, type LineApi } from "../../../renderer/screens/notes/editorCore.ts";

const line = (text: string, done = false): NoteLine => ({ text, isCheckbox: true, done });

/** A stored list that behaves like the operations. */
function setup(texts: string[], maxLines = 5) {
  const store = { lines: texts.map((text) => line(text)), calls: [] as string[] };
  const change = (call: string, next: NoteLine[]) => { store.calls.push(call); store.lines = next; return Promise.resolve(true); };
  const api: LineApi = {
    read: () => Promise.resolve([...store.lines]),
    add: (i, text, isCheckbox) => change(`add ${i} ${text}`, store.lines.toSpliced(i, 0, { text, isCheckbox, done: false })),
    set: (i, patch) => change(`set ${i}`, store.lines.with(i, { ...store.lines[i]!, ...patch })),
    toggle: (i) => change(`toggle ${i}`, store.lines.with(i, { ...store.lines[i]!, done: !store.lines[i]!.done })),
    move: (i, to) => change(`move ${i} ${to}`, store.lines.toSpliced(i, 1).toSpliced(to, 0, store.lines[i]!)),
    remove: (i) => change(`remove ${i}`, store.lines.toSpliced(i, 1)),
    clearDone: () => change("clear", store.lines.filter((l) => !l.done)),
  };
  let n = 0;
  const editor = createEditor({ lines: store.lines, api, maxLines, maxLength: 10, newKey: () => `k${++n}` });
  const texts_ = () => editor.rows().map((row) => row.text);
  const key = (i: number) => editor.rows()[i]!.key;
  return { editor, store, texts: texts_, key };
}

describe("new lines", () => {
  it("shows a blank line below and stores it once it has text", async () => {
    const { editor, store, texts, key } = setup(["a", "c"]);
    const focus = editor.insertBelow(key(0))!;
    expect(focus).toEqual({ key: key(1), caret: 0 });
    expect(texts()).toEqual(["a", "", "c"]);
    expect(store.calls).toEqual([]);
    expect(editor.setText(focus.key, "  b ")).toBe(true);
    await editor.idle();
    expect(store.calls).toEqual(["add 1 b"]);
    expect(key(1)).toBe(focus.key);
  });
  it("never stacks blank lines and drops one left behind", () => {
    const { editor, texts, key } = setup(["a"]);
    const first = editor.insertBelow(null)!;
    expect(editor.insertBelow(first.key)).toEqual({ key: first.key, caret: "end" });
    editor.focused(key(0));
    expect(texts()).toEqual(["a"]);
  });
  it("stops at the list's limit", () => {
    const { editor } = setup(["a", "b"], 2);
    expect(editor.insertBelow(null)).toBeNull();
  });
  it("adds pasted lines in order, as far as there is room", async () => {
    const { editor, store, key } = setup(["a", "z"], 4);
    expect(editor.insertLines(key(0), ["b", "c", "d"])).toHaveLength(2);
    await editor.idle();
    expect(store.lines.map((l) => l.text)).toEqual(["a", "b", "c", "z"]);
  });
});

it("does not store blank text", () => {
  const { editor, store, key } = setup(["a"]);
  expect(editor.setText(key(0), "   ")).toBe(false);
  expect(store.calls).toEqual([]);
});

it("puts the cursor above a removed line, or on the next one at the top", async () => {
  const { editor, store, key } = setup(["a", "b", "c"]);
  expect(editor.remove(key(1))).toEqual({ key: key(0), caret: "end" });
  const next = key(1);
  expect(editor.remove(key(0))).toEqual({ key: next, caret: 0 });
  expect(editor.remove(next)).toBeNull();
  await editor.idle();
  expect(store.lines).toEqual([]);
});

it("moves a line, and only locally when its stored position is the same", async () => {
  const { editor, store, texts, key } = setup(["a", "b"]);
  editor.move(key(1), 0);
  await editor.idle();
  expect(store.calls).toEqual(["move 1 0"]);
  const blank = editor.insertBelow(key(0))!;
  editor.move(blank.key, 0);
  expect(texts()).toEqual(["", "b", "a"]);
  await editor.idle();
  expect(store.calls).toHaveLength(1);
});

describe("changes made in the headset", () => {
  it("edits the right line after lines were added above it", async () => {
    const { editor, store, texts, key } = setup(["a", "b"]);
    store.lines = [line("new"), ...store.lines];
    editor.setText(key(1), "B");
    await editor.idle();
    expect(store.lines.map((l) => l.text)).toEqual(["new", "a", "B"]);
    expect(texts()).toEqual(["new", "a", "B"]);
  });
  it("does not untick a line the headset has just ticked", async () => {
    const { editor, store, key } = setup(["a"]);
    store.lines = [line("a", true)];
    editor.setDone(key(0), true);
    await editor.idle();
    expect(store.calls).toEqual([]);
  });
  it("takes in a new list when nothing is on the way", () => {
    const { editor, texts } = setup(["a"]);
    editor.incoming([line("a", true), line("b")]);
    expect(texts()).toEqual(["a", "b"]);
    expect(editor.rows()[0]!.done).toBe(true);
  });
  it("does not remove the ticked twin of a line the headset removed", async () => {
    const { editor, store, texts, key } = setup(["Pack", "Pack"]);
    store.lines = [line("Pack"), line("Pack", true)];
    editor.incoming(store.lines);
    store.lines = [line("Pack", true)];
    editor.remove(key(0));
    await editor.idle();
    expect(store.calls).toEqual([]);
    expect(store.lines).toEqual([line("Pack", true)]);
    expect(texts()).toEqual(["Pack"]);
    expect(editor.rows()[0]!.done).toBe(true);
  });
  it("shows the stored list again when an edit has no certain target", async () => {
    const { editor, store, texts, key } = setup(["a", "a"]);
    store.lines = [line("n"), line("m"), line("a"), line("a")];
    editor.setText(key(0), "b");
    await editor.idle();
    expect(store.calls).toEqual([]);
    expect(texts()).toEqual(["n", "m", "a", "a"]);
  });
  it("keeps an edit to a line the headset has ticked meanwhile", async () => {
    const { editor, store, key } = setup(["a", "b"]);
    store.lines = [line("a", true), line("b")];
    editor.setText(key(0), "A");
    await editor.idle();
    expect(store.lines).toEqual([line("A", true), line("b")]);
  });
  it("sends changes to the same line one after another", async () => {
    const { editor, store, key } = setup(["a"]);
    editor.setDone(key(0), true);
    editor.setText(key(0), "A");
    editor.remove(key(0));
    await editor.idle();
    expect(store.calls).toEqual(["toggle 0", "set 0", "remove 0"]);
  });
});
