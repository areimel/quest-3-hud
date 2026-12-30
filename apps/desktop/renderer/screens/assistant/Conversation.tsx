import { Bot } from "lucide-react";
import { useEffect, useRef } from "react";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "../../components/EmptyState";
import { LoadFailed } from "../../components/LoadFailed";
import { useMutation, useOp } from "../../data/ops";
import { isRunning, visibleMessages } from "./chatModel";
import { Composer, type ComposerHandle } from "./Composer";
import { sendMessage, setShownThread, stopReply, useTurns } from "./liveStore";
import { Messages } from "./Messages";
import { useToolNames } from "./useToolNames";

const STARTERS = [
  "Add milk to my to-do list",
  "Make a coding profile with a clock and a pomodoro timer",
  "What is on my note lists?",
  "Which profile is active, and what is on it?",
];

interface Props {
  /** Null for a chat that has not been started; it is created with its first message. */
  threadId: string | null;
  provider: string;
  onCreated(threadId: string): void;
  onNew(): void;
}

export function Conversation({ threadId, provider, onCreated, onNew }: Props) {
  const thread = useOp("chat.get", threadId ? { threadId } : null);
  const create = useMutation("chat.create");
  const turns = useTurns();
  const names = useToolNames();
  const composer = useRef<ComposerHandle>(null);
  const live = threadId ? turns.get(threadId) : undefined;
  const running = isRunning(live);
  const { messages, turn } = visibleMessages(thread.data?.messages ?? [], live);
  const loading = thread.loading && !turn;
  const gone = !!threadId && !thread.data && !turn && thread.error?.code === "not_found";

  useEffect(() => { if (!running && !loading) composer.current?.focus(); }, [running, loading, threadId]);

  useEffect(() => {
    setShownThread(threadId);
    return () => setShownThread(null);
  }, [threadId]);

  async function send(message: string) {
    const trimmed = message.trim();
    if (!trimmed || running || loading || create.pending) return;
    let id = threadId;
    if (!id) {
      id = (await create.run({}))?.thread.id ?? null;
      if (!id) return;
      onCreated(id);
    }
    composer.current?.setText("");
    await sendMessage(id, trimmed);
  }

  if (gone) {
    return <EmptyState icon={Bot} message="This chat no longer exists."><Button onClick={onNew}>Start a new chat</Button></EmptyState>;
  }

  return (
    <section aria-label="Chat" className="flex min-h-0 min-w-0 flex-1 flex-col gap-3">
      {thread.error && !turn && (
        <LoadFailed variant="inline" message={thread.error.message} retry={thread.refresh} />
      )}
      {loading ? (
        <div className="flex flex-1 flex-col gap-3"><Skeleton className="ml-auto h-10 w-1/2" /><Skeleton className="h-24 w-3/4" /></div>
      ) : !turn && messages.length === 0 ? (
        <div className="flex min-h-0 flex-1 flex-col overflow-y-auto">
          <EmptyState icon={Bot} message="Ask the assistant to read or change your HUD. It asks before deleting anything.">
            <div className="flex max-w-lg flex-wrap justify-center gap-2">
              {STARTERS.map((s) => <Button key={s} variant="outline" size="sm" className="h-auto py-1.5 whitespace-normal" onClick={() => void send(s)}>{s}</Button>)}
            </div>
            <p className="max-w-md text-xs text-muted-foreground">
              Your messages, and any HUD data the assistant reads to answer them, are sent to {provider}.
            </p>
          </EmptyState>
        </div>
      ) : (
        <Messages threadId={threadId!} messages={messages} turn={turn} names={names} onEdit={(t) => { composer.current?.setText(t); composer.current?.focus(); }} />
      )}
      <Composer ref={composer} running={running} disabled={loading || create.pending}
        onSend={(text) => void send(text)} onStop={() => stopReply(threadId!)} />
    </section>
  );
}
