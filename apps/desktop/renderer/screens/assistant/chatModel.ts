// One reply in progress: the events of `chat.send` folded into what the conversation shows.
import type { OpEvent } from "@quest3hud/core/ops/context";

/** The service refuses an unanswered confirmation after this long (CONFIRM_TIMEOUT_MS in core/ai/chat.ts). */
export const CONFIRM_TIMEOUT_MS = 120_000;
/** A refusal this close to the deadline is the service's timeout, not someone's answer. */
const DEADLINE_SLACK_MS = 1500;

export type ToolState = "running" | "ok" | "failed" | "refused" | "timedOut" | "stopped";

export interface ToolPart {
  kind: "tool";
  toolCallId: string;
  name: string;
  input: unknown;
  state: ToolState;
  /** Why it failed, as the operation said it. */
  note?: string;
  confirm?: { deadlineMs: number; answer?: boolean };
}

export type Part = { kind: "text"; text: string } | ToolPart;

export interface Turn {
  userText: string;
  startedMs: number;
  parts: Part[];
  status: "streaming" | "stopping" | "done" | "stopped" | "error";
  error?: string;
}

export type TurnAction =
  | { type: "event"; event: OpEvent; nowMs: number }
  | { type: "answer"; toolCallId: string; allow: boolean }
  /** `chat.confirmTool` was not taken, so the question is open again. */
  | { type: "answerFailed"; toolCallId: string }
  | { type: "stop" }
  | { type: "done"; text: string }
  | { type: "error"; message: string };

export const newTurn = (userText: string, startedMs: number): Turn =>
  ({ userText, startedMs, parts: [], status: "streaming" });

export const isRunning = (turn: Turn | undefined): boolean =>
  turn?.status === "streaming" || turn?.status === "stopping";

function addText(parts: Part[], text: string): Part[] {
  const last = parts.at(-1);
  if (last?.kind === "text") return [...parts.slice(0, -1), { kind: "text", text: last.text + text }];
  // A step after a tool call starts with a blank line, which its own block does not need.
  const fresh = text.replace(/^\n+/, "");
  return fresh ? [...parts, { kind: "text", text: fresh }] : parts;
}

/** Changes one tool call, adding it first if it was never announced. */
function withTool(parts: Part[], toolCallId: string, start: { name: string; input: unknown } | null, change: (part: ToolPart) => ToolPart): Part[] {
  const found = parts.some((p) => p.kind === "tool" && p.toolCallId === toolCallId);
  const all: Part[] = found || !start ? parts : [...parts, { kind: "tool", toolCallId, ...start, state: "running" }];
  return all.map((p) => (p.kind === "tool" && p.toolCallId === toolCallId ? change(p) : p));
}

function outcome(part: ToolPart, ok: boolean, stopping: boolean, nowMs: number): ToolState {
  if (ok) return "ok";
  if (part.confirm?.answer === false) return "refused";
  if (part.confirm?.answer === true) return "failed";
  if (stopping) return "stopped";
  if (!part.confirm) return "failed";
  return nowMs >= part.confirm.deadlineMs - DEADLINE_SLACK_MS ? "timedOut" : "refused";
}

function fold(turn: Turn, event: OpEvent, nowMs: number): Turn {
  switch (event.type) {
    case "chat.delta":
      return { ...turn, parts: addText(turn.parts, event.text) };
    case "chat.toolCall":
      return { ...turn, parts: withTool(turn.parts, event.toolCallId, event, (p) => p) };
    case "chat.confirm":
      return { ...turn, parts: withTool(turn.parts, event.toolCallId, event, (p) => ({ ...p, confirm: { deadlineMs: nowMs + CONFIRM_TIMEOUT_MS } })) };
    case "chat.toolResult":
      return {
        ...turn,
        parts: withTool(turn.parts, event.toolCallId, null, (p) => {
          const state = outcome(p, event.ok, turn.status === "stopping", nowMs);
          return { ...p, state, ...(state === "failed" && typeof event.result === "string" ? { note: event.result } : {}) };
        }),
      };
  }
}

/** Nothing is left waiting once the reply is over. */
const closeTools = (parts: Part[]): Part[] =>
  parts.map((p) => (p.kind === "tool" && p.state === "running" ? { ...p, state: "stopped" } : p));

const setAnswer = (turn: Turn, toolCallId: string, answer: boolean | undefined): Turn => ({
  ...turn,
  parts: withTool(turn.parts, toolCallId, null, (p) =>
    p.confirm ? { ...p, confirm: { deadlineMs: p.confirm.deadlineMs, ...(answer === undefined ? {} : { answer }) } } : p),
});

export function reduceTurn(turn: Turn, action: TurnAction): Turn {
  switch (action.type) {
    case "event":
      return isRunning(turn) ? fold(turn, action.event, action.nowMs) : turn;
    case "answer":
      return setAnswer(turn, action.toolCallId, action.allow);
    case "answerFailed":
      return setAnswer(turn, action.toolCallId, undefined);
    case "stop":
      return turn.status === "streaming" ? { ...turn, status: "stopping" } : turn;
    case "done": {
      const said = turn.parts.some((p) => p.kind === "text");
      const parts = closeTools(said || !action.text ? turn.parts : addText(turn.parts, action.text));
      return { ...turn, parts, status: turn.status === "stopping" ? "stopped" : "done" };
    }
    case "error": {
      const parts = closeTools(turn.parts);
      return turn.status === "stopping" ? { ...turn, parts, status: "stopped" } : { ...turn, parts, status: "error", error: action.message };
    }
  }
}

/**
 * The saved messages to show beside the live reply. While it is on screen it stands for what was
 * saved since it started; if more than its two messages were saved since, the saved ones win.
 */
export function visibleMessages<M extends { createdMs: number }>(saved: readonly M[], turn: Turn | undefined): { messages: readonly M[]; turn: Turn | undefined } {
  if (!turn) return { messages: saved, turn };
  const older = saved.filter((m) => m.createdMs < turn.startedMs);
  if (!isRunning(turn) && saved.length - older.length > 2) return { messages: saved, turn: undefined };
  return { messages: older, turn };
}
