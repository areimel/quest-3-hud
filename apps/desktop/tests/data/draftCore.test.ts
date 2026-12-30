import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { createDraft, keptCaret } from "../../renderer/data/draftCore";

beforeEach(() => vi.useFakeTimers());
afterEach(() => vi.useRealTimers());

const setup = () => {
  const draft = createDraft({ value: "a", delayMs: 300, onChange: () => {} });
  const commit = vi.fn((_: string) => Promise.resolve<unknown>({}));
  return { draft, commit };
};
const tick = (ms = 0) => vi.advanceTimersByTimeAsync(ms);

describe("createDraft", () => {
  it("commits once, after the last keystroke", async () => {
    const { draft, commit } = setup();
    draft.set("ab", commit);
    await tick(200);
    draft.set("abc", commit);
    await tick(200);
    expect(commit).not.toHaveBeenCalled();
    await tick(100);
    expect(commit.mock.calls).toEqual([["abc"]]);
  });

  it("takes incoming values when idle", () => {
    const { draft } = setup();
    draft.incoming("z");
    expect(draft.get()).toBe("z");
  });

  it("takes incoming values in a focused field nothing was typed into", () => {
    const { draft, commit } = setup();
    draft.focus();
    draft.incoming("theirs");
    expect(draft.get()).toBe("theirs");
    draft.blur();
    expect(commit).not.toHaveBeenCalled();
  });

  it("takes incoming values in a focused field once its save is done", async () => {
    const { draft, commit } = setup();
    draft.focus();
    draft.set("mine", commit);
    await tick(300);
    draft.incoming("mine");
    draft.incoming("theirs");
    expect(draft.get()).toBe("theirs");
  });

  it("keeps the typed spacing when its own save comes back cleaned", async () => {
    const { draft, commit } = setup();
    draft.focus();
    draft.set("hello ", commit);
    await tick(300);
    draft.incoming("hello");
    expect(draft.get()).toBe("hello ");
    draft.set("hello world\n", commit);
    await tick(300);
    draft.incoming("hello world");
    expect(draft.get()).toBe("hello world\n");
  });

  it("holds the late answer to an earlier save", async () => {
    const { draft, commit } = setup();
    draft.focus();
    draft.set("hel ", commit);
    await tick(300);
    draft.set("hello", commit);
    await tick(300);
    draft.incoming("hel");
    expect(draft.get()).toBe("hello");
    draft.incoming("hello");
    draft.incoming("theirs");
    expect(draft.get()).toBe("theirs");
  });

  it("keeps a refused value over an incoming one until blur", async () => {
    const { draft } = setup();
    draft.focus();
    draft.set("", () => false);
    await tick(300);
    draft.incoming("theirs");
    expect(draft.get()).toBe("");
    draft.blur();
    expect(draft.get()).toBe("theirs");
  });

  it("does not overwrite unsaved typing", async () => {
    const { draft, commit } = setup();
    draft.focus();
    draft.set("mine", commit);
    draft.incoming("again");
    expect(draft.get()).toBe("mine");
  });

  it("does not flash the old value between saving and reading back", async () => {
    const { draft, commit } = setup();
    draft.focus();
    draft.set("new", commit);
    draft.blur();
    expect(commit).toHaveBeenCalledWith("new");
    await tick();
    expect(draft.get()).toBe("new");
    draft.incoming("New");   // as the service cleaned it
    expect(draft.get()).toBe("New");
  });

  it("shows the cleaned value on blur when it arrived while still focused", async () => {
    const { draft, commit } = setup();
    draft.focus();
    draft.set("x ", commit);
    await tick(300);
    draft.incoming("x");
    expect(draft.get()).toBe("x ");
    draft.blur();
    expect(draft.get()).toBe("x");
  });

  it("returns to the stored value on blur after a refusal", async () => {
    const { draft } = setup();
    const refuse = () => Promise.resolve(undefined);
    draft.focus();
    draft.set("bad", refuse);
    await tick(300);
    expect(draft.get()).toBe("bad");
    draft.blur();
    expect(draft.get()).toBe("a");
  });

  it("saves a change back to the old value while the earlier save is still running", async () => {
    const { draft } = setup();
    const commit = vi.fn((_: string) => new Promise(() => {}));
    draft.set("b", commit);
    draft.flush();
    draft.set("a", commit);
    draft.flush();
    expect(commit.mock.calls).toEqual([["b"], ["a"]]);
  });

  it("skips a save that changes nothing", async () => {
    const { draft, commit } = setup();
    draft.set("ab", commit);
    draft.set("a", commit);
    await tick(300);
    expect(commit).not.toHaveBeenCalled();
  });
});

describe("keptCaret", () => {
  it("keeps the caret beside the same text", () => {
    expect(keptCaret("milk", "milk and eggs", 2)).toBe(2);
    expect(keptCaret("milk", "oat milk", 4)).toBe(8);
    expect(keptCaret("milk", "milk", 3)).toBe(3);
  });
  it("goes to the end of what changed when the caret was inside it", () => {
    expect(keptCaret("one two three", "one 2 three", 6)).toBe(5);
    expect(keptCaret("abc", "", 2)).toBe(0);
  });
});
