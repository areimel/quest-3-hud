import { describe, expect, it } from "vitest";
import type { OpEvent, ToolStopReason } from "@quest3hud/core/ops/context";
import { CHAT_CONFIRM_TIMEOUT_MS } from "@quest3hud/schema/chat";
import { newTurn, reduceTurn, visibleMessages, type ToolPart, type Turn, type TurnAction } from "../../../renderer/screens/assistant/chatModel";

const threadId = "t1";
const event = (e: OpEvent, nowMs = 0): TurnAction => ({ type: "event", event: e, nowMs });
const delta = (text: string) => event({ type: "chat.delta", threadId, text });
const call = event({ type: "chat.toolCall", threadId, toolCallId: "a", name: "notes.deleteList", input: { listId: "todo" } });
const confirm = event({ type: "chat.confirm", threadId, toolCallId: "a", name: "notes.deleteList", input: { listId: "todo" }, target: "the list \"To-do\" (todo)", fingerprint: "f" }, 1000);
const result = (ok: boolean, reason?: ToolStopReason) =>
  event({ type: "chat.toolResult", threadId, toolCallId: "a", ok, result: "No.", ...(reason ? { reason } : {}) }, 2000);
const asked = { target: "the list \"To-do\" (todo)", deadlineMs: 1000 + CHAT_CONFIRM_TIMEOUT_MS };
const run = (...actions: TurnAction[]): Turn => actions.reduce(reduceTurn, newTurn("hi", 500));
const tool = (turn: Turn) => turn.parts.find((p) => p.kind === "tool") as ToolPart;

describe("reduceTurn", () => {
  it("joins deltas and keeps text and tool calls in order", () => {
    const turn = run(delta("One "), delta("moment."), call, result(true), delta("\n\nDone."));
    expect(turn.parts.map((p) => (p.kind === "text" ? p.text : p.state))).toEqual(["One moment.", "ok", "Done."]);
  });
  it("records why a call failed", () => {
    expect(tool(run(call, result(false)))).toMatchObject({ state: "failed", note: "No." });
  });
  it("keeps the service's target and takes the outcome from its reason", () => {
    expect(tool(run(call, confirm)).confirm).toEqual(asked);
    const allow: TurnAction = { type: "answer", toolCallId: "a", allow: true };
    expect(tool(run(call, confirm, allow, result(true))).state).toBe("ok");
    expect(tool(run(call, confirm, allow, result(false))).state).toBe("failed");
    for (const reason of ["refused", "timedOut", "changed", "stopped"] as const) {
      const part = tool(run(call, confirm, allow, result(false, reason)));
      expect(part.state).toBe(reason);
      expect(part.note).toBeUndefined();
      expect(part.confirm?.target).toBe(asked.target);
    }
  });
  it("opens the question again when the answer was not taken", () => {
    const turn = run(call, confirm, { type: "answer", toolCallId: "a", allow: true }, { type: "answerFailed", toolCallId: "a" });
    expect(tool(turn).confirm).toEqual(asked);
  });
  it("stops: waiting calls are stopped and the end is not an error", () => {
    const turn = run(call, confirm, { type: "stop" }, result(false, "stopped"), { type: "error", message: "stopped" });
    expect(turn.status).toBe("stopped");
    expect(turn.error).toBeUndefined();
    expect(tool(turn).state).toBe("stopped");
  });
  it("shows an error and closes running calls", () => {
    const turn = run(call, { type: "error", message: "No key." });
    expect(turn).toMatchObject({ status: "error", error: "No key." });
    expect(tool(turn).state).toBe("stopped");
  });
  it("uses the final text only when none streamed, and ignores late events", () => {
    expect(run({ type: "done", text: "All set." }).parts).toEqual([{ kind: "text", text: "All set." }]);
    expect(run(delta("All set."), { type: "done", text: "All set." }, delta("x")).parts).toEqual([{ kind: "text", text: "All set." }]);
  });
});

describe("visibleMessages", () => {
  const saved = [100, 200, 600, 700].map((createdMs) => ({ createdMs }));
  it("shows the live reply in place of what was saved since it started", () => {
    expect(visibleMessages(saved, run()).messages).toHaveLength(2);
    expect(visibleMessages(saved, run({ type: "done", text: "" })).turn).toBeDefined();
  });
  it("yields to the saved messages once there are newer ones", () => {
    const later = [...saved, { createdMs: 800 }];
    expect(visibleMessages(later, run({ type: "done", text: "" }))).toEqual({ messages: later, turn: undefined });
  });
});
