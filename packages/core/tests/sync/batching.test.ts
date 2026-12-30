import { describe, expect, it } from "vitest";
import { entryBytes, toBatches } from "../../src/sync/batching.ts";
import { createChangeQueue } from "../../src/sync/changes.ts";
import { readSessionText } from "../../src/sync/incoming.ts";

const limits = { maxDocuments: 3, targetBytes: 400, maxBytes: 1000 };
const item = (length: number) => "x".repeat(length);
const shape = (groups: string[][]) => toBatches(groups, limits).map((batch) => batch.length);

describe("toBatches", () => {
  it("respects the document count and the target size", () => {
    expect(shape(Array.from({ length: 7 }, () => [item(1)]))).toEqual([3, 3, 1]);
    expect(shape([[item(150)], [item(150)]])).toEqual([1, 1]);
  });

  it("keeps a group together, also over the target", () => {
    expect(shape([[item(1), item(1)], [item(1), item(1)]])).toEqual([2, 2]);
    expect(shape([[item(300), item(300)]])).toEqual([2]);
  });

  it("splits a group that no message can hold", () => {
    expect(shape([[item(600), item(600)]])).toEqual([1, 1]);
    expect(shape([[item(1), item(1), item(1), item(1)]])).toEqual([3, 1]);
    expect(entryBytes("é")).toBe(5);
  });

  it("leaves out empty groups", () => {
    expect(shape([[], []])).toEqual([]);
  });
});

describe("createChangeQueue", () => {
  it("merges commits that share a document", () => {
    const queue = createChangeQueue();
    queue.add(["a", "b"]);
    queue.add(["c"]);
    queue.add(["b", "d"]);
    expect(queue.take()).toEqual([["c"], ["a", "b", "d"]]);
    expect(queue.take()).toEqual([]);
  });
});

describe("readSessionText", () => {
  it("sorts messages from unknown ones and errors", () => {
    expect(readSessionText('{"type":"sync.ack","seq":1}').kind).toBe("message");
    expect(readSessionText('{"type":"later"}')).toEqual({ kind: "ignore" });
    expect(readSessionText('{"type":"sync.ack"}')).toEqual({ kind: "error", code: "bad-message" });
    expect(readSessionText("no")).toEqual({ kind: "error", code: "bad-message" });
    expect(readSessionText(" ".repeat(1_048_577))).toEqual({ kind: "error", code: "too-large" });
  });
});
