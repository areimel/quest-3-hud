import { getOp } from "@quest3hud/core/ops/registry";
import { limits } from "@quest3hud/schema/contract";
import { describe, expect, it } from "vitest";
import { countText, emptyCatalogText, facets, searchState, visibleScans, type ScanRow } from "../../../renderer/screens/catalog/catalogModel";
import { appendToNotes, clampDetails, compareDescriptions, detailLines, maxQuestionLength } from "../../../renderer/screens/catalog/entryModel";
import { retryDelay } from "../../../renderer/screens/catalog/pictureRetry";
import { commitsOnBlur, planTags, suggestTags } from "../../../renderer/screens/catalog/tagRules";

const row = (id: string, title: string, savedUtcMs: number, category = "", tags: string[] = []): ScanRow =>
  ({ id, title, savedUtcMs, category, tags, hasPicture: false });
const rows = [row("a", "Saw", 1, "Tool", ["bench"]), row("b", "apple", 3, "Food"), row("c", "Mug", 2, "", ["bench", "desk"])];
const all = { matched: null, tag: null, category: null, sort: "newest" } as const;
const ids = (list: ScanRow[]) => list.map((r) => r.id);

describe("grid", () => {
  it("sorts by date and name", () => {
    expect(ids(visibleScans(rows, all))).toEqual(["b", "c", "a"]);
    expect(ids(visibleScans(rows, { ...all, sort: "oldest" }))).toEqual(["a", "c", "b"]);
    expect(ids(visibleScans(rows, { ...all, sort: "name" }))).toEqual(["b", "c", "a"]);
  });
  it("combines search matches, tag and category", () => {
    expect(ids(visibleScans(rows, { ...all, matched: new Set(["a", "b"]) }))).toEqual(["b", "a"]);
    expect(ids(visibleScans(rows, { ...all, tag: "bench", matched: new Set(["c"]) }))).toEqual(["c"]);
    expect(ids(visibleScans(rows, { ...all, category: "Tool" }))).toEqual(["a"]);
  });
  it("lists facets once and counts", () => {
    expect(facets(rows)).toEqual({ tags: ["bench", "desk"], categories: ["Food", "Tool"] });
    expect(countText(12, 87)).toBe("12 of 87");
    expect(countText(1, 1)).toBe("1 scan");
  });
});

describe("tags", () => {
  it("cleans and splits", () => {
    expect(planTags(" Tool , , BENCH", [])).toEqual({ add: ["tool", "bench"], refusal: null, rest: "" });
  });
  it("refuses duplicates, long tags and too many, keeping them in the input", () => {
    expect(planTags("Tool,x", ["tool"])).toMatchObject({ add: ["x"], rest: "tool" });
    const long = "a".repeat(limits.scanTagMaxLength + 1);
    expect(planTags(long, [])).toMatchObject({ add: [], rest: long });
    expect(planTags(long, []).refusal).toContain(String(limits.scanTagMaxLength));
    const full = Array.from({ length: limits.scanMaxTags - 1 }, (_, i) => `t${i}`);
    expect(planTags("one,two", full)).toMatchObject({ add: ["one"], rest: "two" });
  });
  it("suggests unused tags that match", () => {
    expect(suggestTags("BE", ["bench", "desk", "bed"], ["bed"])).toEqual(["bench"]);
  });
});

describe("entry text", () => {
  it("holds details to the limits", () => {
    const { maxDetails, maxDetailLength } = limits.scanDescription;
    const lines = clampDetails(Array(maxDetails + 2).fill("x".repeat(maxDetailLength + 5)).join("\n")).split("\n");
    expect(lines).toHaveLength(maxDetails);
    expect(lines[0]).toHaveLength(maxDetailLength);
    expect(detailLines(" a \n\n b")).toEqual(["a", "b"]);
  });
  it("compares a proposed description field by field", () => {
    const current = { name: "Saw", category: "Tool", summary: "", details: ["a"] };
    const result = compareDescriptions(current, { name: " Saw ", category: "Hand tool", summary: "", details: ["a", "b"] });
    expect(result.filter((f) => f.changed).map((f) => f.key)).toEqual(["category", "details"]);
    expect(result[3]).toMatchObject({ current: "a", proposed: "a\nb" });
  });
  it("appends to notes within the limit", () => {
    const max = limits.scanNotesMaxLength;
    expect(appendToNotes("", "hi")).toEqual({ notes: "hi", shortened: false });
    expect(appendToNotes("one", "two")).toEqual({ notes: "one\ntwo", shortened: false });
    const cut = appendToNotes("a".repeat(max - 4), "bcdefg");
    expect(cut?.notes).toHaveLength(max);
    expect(cut?.shortened).toBe(true);
    expect(appendToNotes("a".repeat(max - 1), "b")).toBeNull();
  });
});

describe("picture retry", () => {
  it("waits longer each time, then stops", () => {
    const delays = [0, 1, 2, 3, 4].map((n) => retryDelay(n)!);
    expect(delays).toEqual([...delays].sort((a, b) => a - b));
    expect(retryDelay(delays.length)).toBeNull();
  });
});

describe("search", () => {
  const previous = new Set(["a"]);
  const base = { typed: "saw", asked: "saw", ids: ["b"], error: null, previous };
  it("restricts nothing when nothing is typed", () => {
    expect(searchState({ ...base, typed: "" })).toEqual({ status: "current", matched: null });
  });
  it("takes the answer to the typed search", () => {
    expect(searchState(base)).toEqual({ status: "current", matched: new Set(["b"]) });
  });
  it("is pending, with the previous rows, until that answer is in", () => {
    expect(searchState({ ...base, asked: "sa" })).toEqual({ status: "pending", matched: previous });
    expect(searchState({ ...base, ids: undefined })).toEqual({ status: "pending", matched: previous });
  });
  it("matches no row after a failure, even with an older answer", () => {
    expect(searchState({ ...base, error: "Gone" })).toEqual({ status: "failed", matched: new Set(), message: "Gone" });
  });
});

describe("copy by headset state", () => {
  it("asks to pair only when no headset is paired", () => {
    expect(emptyCatalogText("unpaired")).toContain("Pair the headset");
    for (const state of ["unknown", "offline", "connected"] as const) expect(emptyCatalogText(state)).not.toContain("Pair");
    expect(emptyCatalogText("offline")).toContain("reconnects");
  });
});

it("limits a question as the operation does", () => {
  const question = getOp("ai.askScan")!.input.shape.question;
  expect(question.safeParse("a".repeat(maxQuestionLength)).success).toBe(true);
  expect(question.safeParse("a".repeat(maxQuestionLength + 1)).success).toBe(false);
});

it("commits a half-typed tag on leaving the field, but not for a suggestion or another window", () => {
  expect(commitsOnBlur({ toSuggestion: false, stillActive: false })).toBe(true);
  expect(commitsOnBlur({ toSuggestion: true, stillActive: false })).toBe(false);
  expect(commitsOnBlur({ toSuggestion: false, stillActive: true })).toBe(false);
});
