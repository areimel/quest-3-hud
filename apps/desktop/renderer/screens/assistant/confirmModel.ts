// The confirmations waiting for an answer, so that they can be signalled outside their chat. Pure.
import { isRunning, type Turn } from "./chatModel";

export interface PendingConfirm {
  /** One per request: tool call ids can repeat from one reply to the next. */
  key: string;
  threadId: string;
  toolCallId: string;
  name: string;
  target: string;
  deadlineMs: number;
}

export function pendingConfirms(turns: ReadonlyMap<string, Turn>): PendingConfirm[] {
  const pending: PendingConfirm[] = [];
  for (const [threadId, turn] of turns) {
    if (!isRunning(turn)) continue;
    for (const part of turn.parts) {
      if (part.kind !== "tool" || part.state !== "running" || !part.confirm || part.confirm.answer !== undefined) continue;
      const { toolCallId, name, confirm: { target, deadlineMs } } = part;
      pending.push({ key: `${threadId}:${toolCallId}:${deadlineMs}`, threadId, toolCallId, name, target, deadlineMs });
    }
  }
  return pending;
}

/** The requests to announce now: not announced before, and not already on screen. */
export const confirmsToRaise = (pending: readonly PendingConfirm[], shownThreadId: string | null, raised: ReadonlySet<string>): PendingConfirm[] =>
  pending.filter((p) => p.threadId !== shownThreadId && !raised.has(p.key));
