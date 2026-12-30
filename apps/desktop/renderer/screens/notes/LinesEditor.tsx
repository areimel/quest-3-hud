import { useEffect, useRef, useState } from "react";
import { DndContext, KeyboardSensor, PointerSensor, closestCenter, useSensor, useSensors, type DragEndEvent } from "@dnd-kit/core";
import { SortableContext, sortableKeyboardCoordinates, verticalListSortingStrategy } from "@dnd-kit/sortable";
import { Plus } from "lucide-react";
import { limits } from "@quest3hud/schema/contract";
import type { NoteList } from "@quest3hud/schema/documents/notes";
import { Button } from "@/components/ui/button";
import { ConfirmDialog } from "../../components/ConfirmDialog";
import { ticks } from "./counts";
import { LineRow } from "./LineRow";
import { useEditor } from "./useEditor";

const { maxLinesPerList } = limits.notes;

/** The lines of one list. `start` puts the cursor in a new first line of an empty list. */
export function LinesEditor({ list, start }: { list: NoteList; start: boolean }) {
  const { editor, rows, focus, register } = useEditor(list.id, list.lines);
  const [confirming, setConfirming] = useState(false);
  const addButton = useRef<HTMLButtonElement>(null);
  const sensors = useSensors(
    useSensor(PointerSensor, { activationConstraint: { distance: 4 } }),
    useSensor(KeyboardSensor, { coordinateGetter: sortableKeyboardCoordinates }),
  );
  const full = rows.length >= maxLinesPerList && rows.every((row) => row.saved);
  const { done } = ticks(rows);

  useEffect(() => {
    if (start && editor.rows().length === 0) focus(editor.insertBelow(null));
  }, []);

  function onDragEnd({ active, over }: DragEndEvent) {
    if (over) editor.move(String(active.id), rows.findIndex((row) => row.key === over.id));
  }

  return (
    <section aria-label={`Lines of ${list.name}`} className="flex min-w-0 flex-col gap-3">
      <header className="flex flex-wrap items-center gap-3">
        <h2 className="min-w-0 truncate text-lg font-semibold">{list.name}</h2>
        <span className="font-mono text-xs text-muted-foreground">{rows.length} of {maxLinesPerList} lines</span>
        <Button variant="outline" size="sm" className="ml-auto" disabled={done === 0} onClick={() => setConfirming(true)}>
          Clear ticked
        </Button>
      </header>

      {rows.length === 0 && <p className="text-muted-foreground">This list is empty.</p>}
      <DndContext sensors={sensors} collisionDetection={closestCenter} onDragEnd={onDragEnd}>
        <SortableContext items={rows.map((row) => row.key)} strategy={verticalListSortingStrategy}>
          <ul className="flex flex-col gap-0.5">
            {rows.map((row, index) => (
              <LineRow key={row.key} row={row} index={index} rows={rows} editor={editor} focus={focus} register={register} />
            ))}
          </ul>
        </SortableContext>
      </DndContext>

      <div className="flex flex-wrap items-center gap-3">
        <Button ref={addButton} variant="ghost" size="sm" disabled={full} onClick={() => focus(editor.insertBelow(null))}>
          <Plus aria-hidden="true" /> Add line
        </Button>
        {full && <span className="text-sm text-muted-foreground">This list is full: {maxLinesPerList} lines at most.</span>}
      </div>
      <p className="text-xs text-muted-foreground">
        Enter adds a line. Backspace removes an empty one. Alt with the up or down arrow moves a line. Ctrl+Enter ticks it.
      </p>

      <ConfirmDialog
        open={confirming}
        title="Clear ticked lines?"
        description={`Removes ${done} ticked ${done === 1 ? "line" : "lines"} from "${list.name}".`}
        confirmLabel="Clear ticked"
        destructive
        onConfirm={() => editor.clearDone()}
        onOpenChange={setConfirming}
      />
    </section>
  );
}
