// The replies being written, by thread. Held outside the screen, so leaving it loses nothing.
import { useSyncExternalStore } from "react";
import { toast } from "sonner";
import type { OpError } from "@quest3hud/core/ops/errors";
import { invokeOp } from "../../data/ops";
import { isRunning, newTurn, reduceTurn, type Turn, type TurnAction } from "./chatModel";
import { pendingConfirms } from "./confirmModel";

let turns: ReadonlyMap<string, Turn> = new Map();
/** The chat on screen now; null when none is. */
let shown: string | null = null;
const listeners = new Set<() => void>();

function notify(): void {
  for (const listener of [...listeners]) listener();
}

function set(threadId: string, turn: Turn | null): void {
  const next = new Map(turns);
  if (turn) next.set(threadId, turn);
  else next.delete(threadId);
  turns = next;
  notify();
}

function dispatch(threadId: string, action: TurnAction): void {
  const turn = turns.get(threadId);
  if (turn) set(threadId, reduceTurn(turn, action));
}

const subscribe = (listener: () => void): (() => void) => {
  listeners.add(listener);
  return () => void listeners.delete(listener);
};

export const useTurns = (): ReadonlyMap<string, Turn> => useSyncExternalStore(subscribe, () => turns);

/** Changes only when the answer does, not with each streamed token. */
export const useIsAsking = (): boolean => useSyncExternalStore(subscribe, () => pendingConfirms(turns).length > 0);

export const useShownThread = (): string | null => useSyncExternalStore(subscribe, () => shown);

export function setShownThread(threadId: string | null): void {
  if (shown === threadId) return;
  shown = threadId;
  notify();
}

export async function sendMessage(threadId: string, text: string): Promise<void> {
  if (isRunning(turns.get(threadId))) return;
  set(threadId, newTurn(text, Date.now()));
  try {
    const { message } = await invokeOp("chat.send", { threadId, text }, {
      onEvent: (event) => dispatch(threadId, { type: "event", event, nowMs: Date.now() }),
    });
    dispatch(threadId, { type: "done", text: message.text });
  } catch (error) {
    dispatch(threadId, { type: "error", message: (error as OpError).message });
  }
}

export function stopReply(threadId: string): void {
  dispatch(threadId, { type: "stop" });
  invokeOp("chat.stop", { threadId }).catch((error: OpError) => toast.error(error.message));
}

export function answerTool(threadId: string, toolCallId: string, allow: boolean): void {
  dispatch(threadId, { type: "answer", toolCallId, allow });
  invokeOp("chat.confirmTool", { threadId, toolCallId, allow }).catch((error: OpError) => {
    dispatch(threadId, { type: "answerFailed", toolCallId });
    toast.error(error.message);
  });
}

export function forgetThread(threadId: string): void {
  set(threadId, null);
}
