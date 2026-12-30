import { describe, expect, it, vi } from "vitest";
import type { LinkMessage } from "@quest3hud/schema/link/messages";
import type { Revision } from "@quest3hud/schema/link/revisions";
import { MAX_REJECTED, createOutbox } from "../../src/sync/outbox.ts";

const rev = (t: number): Revision => ({ t, d: "pc_0000000000000001" });
const doc = (id: string, t = 1) => ({ id, rev: rev(t), deleted: true });

function outboxFixture() {
  const sent: Extract<LinkMessage, { type: "sync.docs" }>[] = [];
  const rejectedChanged = vi.fn();
  const outbox = createOutbox({
    send: (message) => void sent.push(message as (typeof sent)[number]),
    log: { info: () => {}, warn: () => {}, error: () => {} },
    timers: { set: () => 0, clear: () => {} },
    ackOverdue: () => {},
    rejectedChanged,
  });
  const reject = (id: string, t = 1) =>
    outbox.reject({
      type: "sync.reject",
      seq: 1,
      docs: [{ id, rev: rev(t), code: "limit", message: "no" }],
    });
  const rejectedIds = () => outbox.rejected.map((entry) => entry.id);
  return { outbox, sent, reject, rejectedIds, rejectedChanged };
}

describe("rejections", () => {
  it("takes one for the revision that was sent, and does not send it again", () => {
    const { outbox, reject, rejectedIds } = outboxFixture();
    outbox.send([[doc("notes/a")]]);
    reject("notes/a");
    expect(rejectedIds()).toEqual(["notes/a"]);
    expect(outbox.send([[doc("notes/a")]])).toBe(0);
  });

  it("ignores one for a document or revision that was never sent", () => {
    const { outbox, reject, rejectedIds, rejectedChanged } = outboxFixture();
    outbox.send([[doc("notes/a", 2)]]);
    reject("notes/never");
    reject("notes/a", 3);
    expect(rejectedIds()).toEqual([]);
    expect(rejectedChanged).not.toHaveBeenCalled();
    expect(outbox.send([[doc("notes/a", 3)]])).toBe(1);
  });

  it("ignores one for an older revision than the latest sent", () => {
    const { outbox, reject, rejectedIds } = outboxFixture();
    outbox.send([[doc("notes/a", 1)]]);
    outbox.send([[doc("notes/a", 2)]]);
    reject("notes/a", 1);
    expect(rejectedIds()).toEqual([]);
    reject("notes/a", 2);
    expect(rejectedIds()).toEqual(["notes/a"]);
  });

  it("ignores one that comes after the message was acknowledged", () => {
    const { outbox, reject, rejectedIds } = outboxFixture();
    outbox.send([[doc("notes/a")]]);
    outbox.ack(1);
    reject("notes/a");
    expect(rejectedIds()).toEqual([]);
  });

  it("keeps the record of a newer send when the older message is acknowledged", () => {
    const { outbox, reject, rejectedIds } = outboxFixture();
    outbox.send([[doc("notes/a", 1)]]);
    outbox.send([[doc("notes/a", 2)]]);
    outbox.ack(1);
    reject("notes/a", 2);
    expect(rejectedIds()).toEqual(["notes/a"]);
  });

  it("forgets one when the peer's newer version was applied", () => {
    const { outbox, reject, rejectedIds, rejectedChanged } = outboxFixture();
    outbox.send([[doc("notes/a"), doc("notes/b")]]);
    reject("notes/a");
    rejectedChanged.mockClear();
    outbox.applied("notes/a");
    outbox.applied("notes/b");
    expect(rejectedIds()).toEqual([]);
    expect(rejectedChanged).toHaveBeenCalledOnce();
    reject("notes/b");
    expect(rejectedIds()).toEqual([]);
  });

  it("keeps a bounded number, the newest", () => {
    const { outbox, reject, rejectedIds } = outboxFixture();
    for (let i = 0; i <= MAX_REJECTED; i++) {
      outbox.send([[doc(`notes/n${i}`)]]);
      reject(`notes/n${i}`);
    }
    expect(rejectedIds()).toHaveLength(MAX_REJECTED);
    expect(rejectedIds()).not.toContain("notes/n0");
    expect(rejectedIds().at(-1)).toBe(`notes/n${MAX_REJECTED}`);
  });
});

describe("messages", () => {
  it("never holds two ids that differ only in case", () => {
    const { outbox, sent } = outboxFixture();
    expect(outbox.send([[doc("notes/a")], [doc("notes/A")], [doc("notes/b")]])).toBe(3);
    expect(sent.map((message) => message.docs.map((entry) => entry.id))).toEqual([
      ["notes/a", "notes/b"],
      ["notes/A"],
    ]);
    expect(sent.map((message) => message.seq)).toEqual([1, 2]);
  });
});
