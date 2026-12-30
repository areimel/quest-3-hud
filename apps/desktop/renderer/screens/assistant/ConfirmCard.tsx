import { useEffect, useId, useRef, useState } from "react";
import { Button } from "@/components/ui/button";
import type { ToolPart } from "./chatModel";
import { clockText, secondsLeft } from "./countdown";
import { answerTool } from "./liveStore";
import { actionText } from "./toolText";

interface Props { threadId: string; part: ToolPart; summary: string | undefined }

/** Asks before the assistant runs something that loses data. */
export function ConfirmCard({ threadId, part, summary }: Props) {
  const { target, deadlineMs, answer } = part.confirm!;
  const [now, setNow] = useState(Date.now);
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 500);
    return () => clearInterval(timer);
  }, []);
  const refuse = useRef<HTMLButtonElement>(null);
  const text = useId();
  // The safe answer takes the keyboard, so the question cannot pass unnoticed.
  useEffect(() => refuse.current?.focus(), []);
  const left = secondsLeft(deadlineMs, now);
  const action = actionText(part.name, summary);
  return (
    <div role="group" aria-label="The assistant asks to do this" className="flex flex-col gap-2 rounded-md border border-destructive/50 bg-card p-3">
      <div id={text} className="select-text">
        <p className="font-medium">{action}?</p>
        <p className="break-words">{target}</p>
      </div>
      <div className="flex flex-wrap items-center gap-2">
        <Button size="sm" variant="destructive" disabled={answer !== undefined || left === 0} onClick={() => answerTool(threadId, part.toolCallId, true)}>Allow</Button>
        <Button ref={refuse} aria-describedby={text} size="sm" variant="outline" disabled={answer !== undefined || left === 0} onClick={() => answerTool(threadId, part.toolCallId, false)}>Refuse</Button>
        <span className="text-xs text-muted-foreground">
          {answer !== undefined ? (answer ? "Allowed." : "Refused.")
            : left > 0 ? <>Refused automatically in <span className="font-mono">{clockText(left)}</span></>
            : "No answer in time."}
        </span>
      </div>
    </div>
  );
}
