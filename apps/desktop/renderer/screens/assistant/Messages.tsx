import { memo, useEffect, useRef } from "react";
import { Button } from "@/components/ui/button";
import type { OpOutput } from "@quest3hud/core/ops/registry";
import { isRunning, type Turn } from "./chatModel";
import { ConfirmCard } from "./ConfirmCard";
import { SafeText } from "./SafeText";
import { ToolRow } from "./ToolRow";
import type { ToolNames } from "./useToolNames";

type Message = OpOutput<"chat.get">["messages"][number];

function UserMessage({ text }: { text: string }) {
  return (
    <div className="ml-auto max-w-[80%] rounded-lg bg-secondary px-3 py-2 text-secondary-foreground">
      <span className="sr-only">You: </span>
      <p className="break-words whitespace-pre-wrap select-text">{text}</p>
    </div>
  );
}

// Memoised: a long history is not drawn again for each streamed token.
const Saved = memo(function Saved({ message, names }: { message: Message; names: ToolNames }) {
  if (message.role === "user") return <UserMessage text={message.text} />;
  return (
    <div className="flex flex-col gap-2">
      <span className="sr-only">Assistant: </span>
      {message.toolCalls?.map((call) => (
        <ToolRow key={call.toolCallId} name={call.name} state={call.ok === undefined ? "stopped" : call.ok ? "ok" : "failed"} names={names} />
      ))}
      {message.text && <SafeText text={message.text} />}
    </div>
  );
});

function Live({ threadId, turn, names, onEdit }: { threadId: string; turn: Turn; names: ToolNames; onEdit(text: string): void }) {
  return (
    <>
      <UserMessage text={turn.userText} />
      <div className="flex flex-col gap-2">
        <span className="sr-only">Assistant: </span>
        {turn.parts.map((part, i) => {
          if (part.kind === "text") return <SafeText key={i} text={part.text} />;
          if (part.confirm && part.state === "running") return <ConfirmCard key={part.toolCallId} threadId={threadId} part={part} summary={names.summaries.get(part.name)} />;
          return <ToolRow key={part.toolCallId} name={part.name} input={part.input} confirmed={part.confirm?.target} state={part.state} note={part.note} names={names} />;
        })}
        {isRunning(turn) && <p className="text-xs text-muted-foreground" role="status">{turn.status === "stopping" ? "Stopping…" : "Writing…"}</p>}
        {turn.status === "stopped" && <p className="text-xs text-muted-foreground">Stopped.</p>}
        {turn.status === "error" && (
          <div role="alert" className="flex flex-wrap items-center gap-2 text-destructive">
            <p>{turn.error}</p>
            <Button size="sm" variant="outline" onClick={() => onEdit(turn.userText)}>Edit and send again</Button>
          </div>
        )}
      </div>
    </>
  );
}

interface Props {
  threadId: string;
  messages: readonly Message[];
  turn: Turn | undefined;
  names: ToolNames;
  onEdit(text: string): void;
}

export function Messages({ threadId, messages, turn, names, onEdit }: Props) {
  const box = useRef<HTMLDivElement>(null);
  /** Follows the reply unless the person has scrolled up to read. */
  const pinned = useRef(true);
  useEffect(() => { pinned.current = true; }, [threadId, turn?.startedMs]);
  useEffect(() => {
    if (pinned.current && box.current) box.current.scrollTop = box.current.scrollHeight;
  }, [messages, turn]);
  return (
    <div ref={box} tabIndex={0} aria-label="Conversation" className="min-h-0 flex-1 overflow-y-auto pr-2 focus-visible:outline-2 focus-visible:outline-ring"
      onScroll={(e) => { const el = e.currentTarget; pinned.current = el.scrollHeight - el.scrollTop - el.clientHeight < 40; }}>
      <div className="mx-auto flex max-w-3xl flex-col gap-4">
        {messages.map((m) => <Saved key={m.id} message={m} names={names} />)}
        {turn && <Live threadId={threadId} turn={turn} names={names} onEdit={onEdit} />}
      </div>
    </div>
  );
}
