import { useEffect, useRef, useState } from "react";
import { NotebookPen, Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "../../components/EmptyState";
import { Screen } from "../../components/Screen";
import { useMutation, useOp } from "../../data/ops";
import type { ScreenProps } from "../types";
import { ConfirmDialog } from "../../components/ConfirmDialog";
import { LinesEditor } from "./LinesEditor";
import { ListRow, type ListSummary } from "./ListRow";
import { LoadFailed } from "../../components/LoadFailed";
import { NewListField } from "./NewListField";

export default function NotesScreen({ itemId, navigate }: ScreenProps) {
  const { data, error, loading, refresh } = useOp("notes.lists");
  const remove = useMutation("notes.deleteList");
  const [creating, setCreating] = useState(false);
  /** A list just made here, which the lists read may not hold yet. */
  const [created, setCreated] = useState<string | null>(null);
  const [renaming, setRenaming] = useState<{ id: string; order: string[] } | null>(null);
  const [deleting, setDeleting] = useState<ListSummary | null>(null);
  const newButton = useRef<HTMLButtonElement>(null);

  const read = data?.lists ?? [];
  // Lists are sorted by name: the order is held while one is renamed, so the field stays put.
  const lists = renaming ? read.toSorted((a, b) => renaming.order.indexOf(a.id) - renaming.order.indexOf(b.id)) : read;
  const wanted = lists.find((list) => list.id === itemId)?.id ?? (itemId !== null && itemId === created ? itemId : null);
  const selected = wanted ?? lists[0]?.id;

  useEffect(() => {
    // The new list's editor has had its chance to start a first line once another is opened.
    if (created !== null && itemId !== created) setCreated(null);
  }, [itemId, created]);

  const newList = data && !creating && (
    <Button ref={newButton} variant="outline" size="sm" onClick={() => setCreating(true)}>
      <Plus aria-hidden="true" /> New list
    </Button>
  );
  const field = creating && (
    <NewListField
      lists={lists}
      onCreated={(id) => { setCreating(false); setCreated(id); navigate("notes", id); }}
      onCancel={() => setCreating(false)}
    />
  );

  return (
    <Screen title="Notes" description="Notes and to-do lists shown in the HUD.">
      {loading ? (
        <div aria-busy="true" className="grid grid-cols-[14rem_minmax(0,1fr)] gap-6">
          <Skeleton className="h-40" />
          <Skeleton className="h-64" />
        </div>
      ) : !data ? (
        <LoadFailed message={error?.message ?? "The lists could not be read."} retry={refresh} />
      ) : lists.length === 0 ? (
        <EmptyState icon={NotebookPen} message="No lists yet.">{newList || <div className="w-64">{field}</div>}</EmptyState>
      ) : (
        <div className="grid grid-cols-[14rem_minmax(0,1fr)] items-start gap-6 xl:grid-cols-[18rem_minmax(0,48rem)]">
          <nav aria-label="Lists" className="flex flex-col gap-2">
            <ul className="flex flex-col gap-1">
              {lists.map((list) => (
                <ListRow
                  key={list.id}
                  list={list}
                  lists={lists}
                  selected={list.id === selected}
                  renaming={renaming?.id === list.id}
                  onSelect={() => navigate("notes", list.id)}
                  onRename={(on) => setRenaming(on ? { id: list.id, order: lists.map((other) => other.id) } : null)}
                  onDelete={() => setDeleting(list)}
                />
              ))}
            </ul>
            {newList}
            {field}
          </nav>
          {selected && <SelectedList key={selected} listId={selected} start={selected === created} />}
        </div>
      )}
      <ConfirmDialog
        open={deleting !== null}
        title={`Delete "${deleting?.name}"?`}
        description={`The list and its ${deleting?.lineCount} ${deleting?.lineCount === 1 ? "line" : "lines"} are deleted, here and in the headset.`}
        confirmLabel="Delete list"
        destructive
        onConfirm={() => {
          if (!deleting) return;
          if (deleting.id === created) setCreated(null);
          void remove.run({ listId: deleting.id });
        }}
        onOpenChange={(open) => { if (!open) setDeleting(null); }}
      />
    </Screen>
  );
}

function SelectedList({ listId, start }: { listId: string; start: boolean }) {
  const { data, error, loading, refresh } = useOp("notes.get", { listId });
  if (loading) return <Skeleton aria-busy="true" className="h-64" />;
  if (!data) return <LoadFailed message={error?.message ?? "The list could not be read."} retry={refresh} />;
  return <LinesEditor key={data.id} list={data} start={start} />;
}
