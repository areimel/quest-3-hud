import { Plus, Trash2 } from "lucide-react";
import { useState } from "react";
import {
  AlertDialog, AlertDialogAction, AlertDialogCancel, AlertDialogContent, AlertDialogDescription, AlertDialogFooter,
  AlertDialogHeader, AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { useMutation, type OpQuery } from "../../data/ops";
import { isRunning } from "./chatModel";
import { forgetThread, stopReply, useTurns } from "./liveStore";

interface Props {
  threads: OpQuery<"chat.threads">;
  selected: string | null;
  onSelect(threadId: string | null): void;
}

export function ThreadList({ threads, selected, onSelect }: Props) {
  const [deleting, setDeleting] = useState<{ id: string; title: string } | null>(null);
  const remove = useMutation("chat.delete");
  const turns = useTurns();

  async function confirmDelete(id: string) {
    if (isRunning(turns.get(id))) stopReply(id);
    if (!(await remove.run({ threadId: id }))) return;
    forgetThread(id);
    if (selected === id) onSelect(null);
  }

  return (
    <nav aria-label="Chats" className="flex w-56 shrink-0 flex-col gap-2 border-r pr-3">
      <Button variant="outline" onClick={() => onSelect(null)}><Plus aria-hidden="true" />New chat</Button>
      {threads.loading && <><Skeleton className="h-8" /><Skeleton className="h-8" /></>}
      {threads.error && (
        <div role="alert" className="flex flex-col items-start gap-1 text-xs text-destructive">
          <p>{threads.error.message}</p>
          <Button size="sm" variant="outline" onClick={threads.refresh}>Try again</Button>
        </div>
      )}
      {threads.data?.threads.length === 0 && <p className="px-2 text-xs text-muted-foreground">No chats yet.</p>}
      <ul className="min-h-0 flex-1 overflow-y-auto">
        {threads.data?.threads.map((t) => (
          <li key={t.id} className={`group flex items-center gap-0.5 rounded-md ${t.id === selected ? "bg-accent text-accent-foreground" : "hover:bg-accent/50"}`}>
            {/* Chats are named from their first message; there is no operation to rename one. */}
            <button type="button" aria-current={t.id === selected} title={t.title} onClick={() => onSelect(t.id)}
              className="min-w-0 flex-1 truncate rounded-md px-2 py-1.5 text-left focus-visible:outline-2 focus-visible:outline-ring">
              {t.title}
              {isRunning(turns.get(t.id)) && <span className="ml-1 text-xs text-muted-foreground">· writing</span>}
            </button>
            <Button size="icon-sm" variant="ghost" aria-label={`Delete chat ${t.title}`} className="opacity-0 group-hover:opacity-100 focus-visible:opacity-100"
              onClick={() => setDeleting(t)}>
              <Trash2 aria-hidden="true" />
            </Button>
          </li>
        ))}
      </ul>
      <AlertDialog open={!!deleting} onOpenChange={(open) => { if (!open) setDeleting(null); }}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>Delete this chat?</AlertDialogTitle>
            <AlertDialogDescription>“{deleting?.title}” and its messages are deleted. Changes the assistant made to your HUD stay.</AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Cancel</AlertDialogCancel>
            <AlertDialogAction variant="destructive" onClick={() => { if (deleting) void confirmDelete(deleting.id); }}>Delete chat</AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </nav>
  );
}
