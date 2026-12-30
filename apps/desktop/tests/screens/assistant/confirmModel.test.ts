import { describe, expect, it } from "vitest";
import { newTurn, reduceTurn, type Turn } from "../../../renderer/screens/assistant/chatModel";
import { confirmsToRaise, pendingConfirms } from "../../../renderer/screens/assistant/confirmModel";

const asked = (): Turn => reduceTurn(newTurn("delete it", 0), {
  type: "event",
  event: { type: "chat.confirm", threadId: "a", fingerprint: "f", toolCallId: "t1", name: "profiles.delete", input: {}, target: "the profile Work" },
  nowMs: 1000,
});

describe("pending confirmations", () => {
  it("lists the requests that wait for an answer, with their thread", () => {
    const [only, ...rest] = pendingConfirms(new Map([["a", asked()], ["b", newTurn("hi", 0)]]));
    expect(rest).toEqual([]);
    expect(only).toMatchObject({ threadId: "a", toolCallId: "t1", target: "the profile Work" });
  });
  it("drops an answered one and one whose reply is over", () => {
    expect(pendingConfirms(new Map([["a", reduceTurn(asked(), { type: "answer", toolCallId: "t1", allow: false })]]))).toEqual([]);
    expect(pendingConfirms(new Map([["a", reduceTurn(asked(), { type: "done", text: "" })]]))).toEqual([]);
  });
  it("raises a request once, and not while its chat is on screen", () => {
    const pending = pendingConfirms(new Map([["a", asked()]]));
    const raised = new Set<string>();
    expect(confirmsToRaise(pending, "a", raised)).toEqual([]);
    expect(confirmsToRaise(pending, "b", raised)).toEqual(pending);
    expect(confirmsToRaise(pending, null, new Set([pending[0]!.key]))).toEqual([]);
  });
});
