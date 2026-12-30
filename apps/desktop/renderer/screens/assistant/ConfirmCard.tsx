import { useEffect, useRef, useState } from "react";
import { Button } from "@/components/ui/button";
import { useOp } from "../../data/ops";
import type { ToolPart } from "./chatModel";
import { clockText, secondsLeft } from "./countdown";
import { answerTool } from "./liveStore";
import { actionText, targetText } from "./toolText";
import type { ToolNames } from "./useToolNames";

/** What a removal would take, read from the profile or list before it happens. */
function useDetail(name: string, input: unknown): string | null {
  const { listId, profileId, groupId, index } = (input ?? {}) as { listId?: string; profileId?: string; groupId?: string; index?: number };
  const profiles = useOp("profiles.list").data?.profiles;
  const ref = profileId ?? profiles?.find((p) => p.active)?.id;
  const widgets = name === "profiles.removeWidget" || name === "profiles.removeGroup";
  const profile = useOp("profiles.get", widgets && ref ? { profileId: ref } : null).data?.profile;
  const list = useOp("notes.get", name === "notes.removeLine" && listId ? { listId } : null).data;
  if (list && index !== undefined) {
    const line = list.lines[index];
    return line ? `Line: “${line.text}”` : null;
  }
  const group = profile?.groups.find((g) => g.id === groupId);
  if (!group) return null;
  const chosen = name === "profiles.removeWidget" ? group.widgets.slice(index ?? 0, (index ?? 0) + 1) : group.widgets;
  return chosen.length ? `${chosen.map((w) => w.widget).join(", ")} in ${group.section}` : null;
}

/** Asks before the assistant runs something that loses data. */
export function ConfirmCard({ threadId, part, names }: { threadId: string; part: ToolPart; names: ToolNames }) {
  const { deadlineMs, answer } = part.confirm!;
  const [now, setNow] = useState(Date.now);
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 500);
    return () => clearInterval(timer);
  }, []);
  // Kept as first resolved, so a line that shifts under us is not renamed.
  const found = useDetail(part.name, part.input);
  const detail = useRef<string | null>(null);
  detail.current ??= found;
  const left = secondsLeft(deadlineMs, now);
  const target = targetText(part.name, part.input, names.lookups);
  const action = actionText(part.name, names.summaries.get(part.name));
  return (
    <div role="group" aria-label="The assistant asks to do this" className="flex flex-col gap-2 rounded-md border border-destructive/50 bg-card p-3">
      <div className="select-text">
        <p className="font-medium" aria-live="polite">{action}?</p>
        {target && <p className="break-words">{target}</p>}
        {detail.current && <p className="break-words text-muted-foreground">{detail.current}</p>}
      </div>
      <div className="flex flex-wrap items-center gap-2">
        <Button size="sm" variant="destructive" disabled={answer !== undefined || left === 0} onClick={() => answerTool(threadId, part.toolCallId, true)}>Allow</Button>
        <Button size="sm" variant="outline" disabled={answer !== undefined || left === 0} onClick={() => answerTool(threadId, part.toolCallId, false)}>Refuse</Button>
        <span className="text-xs text-muted-foreground">
          {answer !== undefined ? (answer ? "Allowed." : "Refused.")
            : left > 0 ? <>Refused automatically in <span className="font-mono">{clockText(left)}</span></>
            : "No answer in time."}
        </span>
      </div>
    </div>
  );
}
