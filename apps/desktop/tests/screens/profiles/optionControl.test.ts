import { afterEach, describe, expect, it, vi } from "vitest";
import { createDraft } from "../../../renderer/data/draftCore";
import type { GroupView } from "../../../renderer/screens/profiles/groups";
import { UNSET, canSaveOption, optionControl, optionInput, optionSummary, toggleChoice } from "../../../renderer/screens/profiles/optionControl";

const list = { key: "list", values: ["Bench"], meaning: "", multiple: false };
const show = { key: "show", values: ["cpu", "gpu", "ram"], labels: { cpu: "CPU", gpu: "GPU", ram: "RAM" }, meaning: "", multiple: true };

describe("option controls", () => {
  it("is a select when the values are known", () => {
    expect(optionControl(list, undefined)).toMatchObject({ kind: "select", value: UNSET });
    expect(optionControl(list, "Bench")).toMatchObject({ kind: "select", value: "Bench" });
    expect(optionControl(list, "bench")).toMatchObject({ kind: "select", value: "Bench" });
  });
  it("keeps a value that is no longer offered", () => {
    const control = optionControl(list, "Gone");
    expect(control.kind === "select" && control.choices.at(-1)).toEqual({ value: "Gone", label: "Gone (missing)" });
  });
  it("is a text field otherwise", () => {
    expect(optionControl({ key: "x", meaning: "", multiple: false }, "a")).toEqual({ kind: "text", value: "a" });
  });
  it("sends empty to remove", () => {
    expect(optionInput(UNSET)).toBe("");
    expect(optionInput("Bench")).toBe("Bench");
  });
});

describe("multiple choices", () => {
  const boxes = (stored?: string) => {
    const control = optionControl(show, stored);
    if (control.kind !== "multiple") throw new Error(control.kind);
    return control.choices;
  };
  const ticked = (stored?: string) => boxes(stored).filter((c) => c.checked).map((c) => c.value);

  it("ticks everything when nothing is stored, under the labels", () => {
    expect(ticked()).toEqual(["cpu", "gpu", "ram"]);
    expect(ticked("")).toEqual(["cpu", "gpu", "ram"]);
    expect(boxes().map((c) => c.label)).toEqual(["CPU", "GPU", "RAM"]);
    expect(boxes().some((c) => c.locked)).toBe(false);
  });
  it("ignores unknown ids, and drops them on the next change", () => {
    expect(ticked("fan,ram,cpu")).toEqual(["cpu", "ram"]);
    expect(ticked("fan")).toEqual(["cpu", "gpu", "ram"]);
    expect(toggleChoice(show, "fan,ram", "cpu", true)).toBe("cpu,ram");
  });
  it("reads ids as the headset does, whatever their case and spacing", () => {
    expect(ticked("CPU, ram,cpu")).toEqual(["cpu", "ram"]);
    expect(toggleChoice(show, "CPU, ram", "ram", false)).toBe("cpu");
  });
  it("keeps the contract's order, and stores nothing for all", () => {
    expect(toggleChoice(show, "ram", "cpu", true)).toBe("cpu,ram");
    expect(toggleChoice(show, undefined, "gpu", false)).toBe("cpu,ram");
    expect(toggleChoice(show, "cpu,ram", "gpu", true)).toBe("");
  });
  it("holds on to the last ticked box", () => {
    expect(boxes("gpu").map((c) => c.locked)).toEqual([false, true, false]);
    expect(toggleChoice(show, "gpu", "gpu", false)).toBe("gpu");
  });
  it("says what is stored in words", () => {
    const skin = { key: "skin", values: ["Bars"], meaning: "", multiple: false };
    expect(optionSummary([skin, show], { skin: "Bars", show: "cpu,gpu" })).toBe("Bars, CPU, GPU");
    expect(optionSummary([], { page: "2" })).toBe("2");
  });
});

describe("quick ticks", () => {
  afterEach(() => vi.useRealTimers());

  it("keep both, even when the first save is read back late", async () => {
    vi.useFakeTimers();
    const saved: string[] = [];
    const commit = (value: string) => { saved.push(value); return Promise.resolve(true); };
    const draft = createDraft({ value: "", delayMs: 300, onChange: () => {} });
    const untick = (id: string) => draft.set(toggleChoice(show, draft.get(), id, false), commit);

    draft.focus();
    untick("cpu");
    await vi.advanceTimersByTimeAsync(300);
    untick("gpu");
    draft.incoming("gpu,ram");
    await vi.advanceTimersByTimeAsync(300);

    expect(saved).toEqual(["gpu,ram", "ram"]);
    expect(draft.get()).toBe("ram");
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
