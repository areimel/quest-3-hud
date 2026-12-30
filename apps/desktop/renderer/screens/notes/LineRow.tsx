import { useCallback, type ClipboardEvent, type KeyboardEvent } from "react";
import { toast } from "sonner";
import { useSortable } from "@dnd-kit/sortable";
import { CSS } from "@dnd-kit/utilities";
import { GripVertical, MoreHorizontal } from "lucide-react";
import { limits } from "@quest3hud/schema/contract";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { useDraft } from "../../data/useDraft";
import { lengthHint } from "./counts";
import type { Editor, Focus } from "./editorCore";
import { LineMenu } from "./LineMenu";
import { lineAction } from "./lineKeys";
import { pasteNotice, planPaste } from "./paste";
import type { Row } from "./rows";

const { maxLinesPerList, maxLineLength } = limits.notes;

interface Props {
  row: Row;
  index: number;
  rows: readonly Row[];
  editor: Editor;
  focus(target: Focus | null): void;
  register(key: string, field: HTMLInputElement | null): void;
}

export function LineRow({ row, index, rows, editor, focus, register }: Props) {
  const draft = useDraft(row.text, (text) => Promise.resolve(editor.setText(row.key, text)));
  const sortable = useSortable({ id: row.key });
  const ref = useCallback((field: HTMLInputElement | null) => register(row.key, field), [register, row.key]);
  const label = `Line ${index + 1}`;
  const count = lengthHint(draft.value.length, maxLineLength);

  function moveBy(step: number, caret: number | "end") {
    draft.flush();
    editor.move(row.key, index + step);
    focus({ key: row.key, caret });
  }

  function onKeyDown(event: KeyboardEvent<HTMLInputElement>) {
    const action = lineAction(event.nativeEvent, draft.value === "");
    if (!action) return;
    event.preventDefault();
    const caret = event.currentTarget.selectionStart ?? "end";
    if (action === "up" || action === "down") {
      const next = rows[index + (action === "up" ? -1 : 1)];
      if (next) focus({ key: next.key, caret });
    } else if (action === "move-up" || action === "move-down") {
      moveBy(action === "move-up" ? -1 : 1, caret);
    } else if (action === "remove") {
      focus(editor.remove(row.key));
    } else {
      draft.flush();
      if (action === "tick") editor.setDone(row.key, !row.done);
      else {
        const target = editor.insertBelow(row.key);
        if (target) focus(target);
        else toast(`This list is full: it holds at most ${maxLinesPerList} lines.`, { id: "list-full" });
      }
    }
  }

  function onPaste(event: ClipboardEvent<HTMLInputElement>) {
    const { selectionStart, selectionEnd, value } = event.currentTarget;
    const plan = planPaste(event.clipboardData.getData("text/plain"), {
      before: value.slice(0, selectionStart ?? value.length),
      after: value.slice(selectionEnd ?? value.length),
      room: maxLinesPerList - rows.length,
      maxLength: maxLineLength,
    });
    if (!plan) return;
    event.preventDefault();
    draft.set(plan.head);
    draft.flush();
    const added = editor.insertLines(row.key, plan.rest);
    focus({ key: plan.line === 0 ? row.key : added[plan.line - 1] ?? row.key, caret: plan.caret });
    const notice = pasteNotice(plan, maxLinesPerList, maxLineLength);
    if (notice) toast.warning(notice);
  }

  return (
    <li
      ref={sortable.setNodeRef}
      style={{ transform: CSS.Translate.toString(sortable.transform), transition: sortable.transition }}
      className={`group flex items-center gap-2 rounded-md px-1 focus-within:bg-accent/50 ${sortable.isDragging ? "relative z-10 bg-accent" : ""}`}
    >
      <Button
        ref={sortable.setActivatorNodeRef}
        variant="ghost" size="icon-xs" aria-label={`Drag to reorder ${label.toLowerCase()}`}
        className="cursor-grab touch-none text-muted-foreground"
        {...sortable.attributes} {...sortable.listeners}
      >
        <GripVertical aria-hidden="true" />
      </Button>
      {row.isCheckbox
        ? <Checkbox
            checked={row.done} disabled={!row.saved}
            aria-label={`${label} done`}
            onCheckedChange={(done) => { draft.flush(); editor.setDone(row.key, done === true); }}
          />
        : <span aria-hidden="true" className="flex size-4 items-center justify-center text-muted-foreground">–</span>}
      <input
        ref={ref}
        value={draft.value}
        maxLength={maxLineLength}
        aria-label={label}
        placeholder={row.saved ? "Empty lines are not saved" : "Type a line"}
        onChange={(event) => draft.set(event.target.value)}
        onKeyDown={onKeyDown}
        onPaste={onPaste}
        onFocus={() => { draft.bind.onFocus(); editor.focused(row.key); }}
        onBlur={draft.bind.onBlur}
        className={`h-8 min-w-0 flex-1 rounded-sm bg-transparent px-1 text-sm outline-none placeholder:text-muted-foreground focus-visible:ring-2 focus-visible:ring-ring/50 ${row.done ? "text-muted-foreground line-through" : ""}`}
      />
      {count && (
        <span className={`font-mono text-xs ${draft.value.length >= maxLineLength ? "text-destructive" : "text-muted-foreground"}`}>
          {count}
        </span>
      )}
      <LineMenu
        label={label}
        isCheckbox={row.isCheckbox}
        first={index === 0}
        last={index === rows.length - 1}
        onKind={(isCheckbox) => { draft.flush(); editor.setCheckbox(row.key, isCheckbox); focus({ key: row.key, caret: "end" }); }}
        onMove={(step) => moveBy(step, "end")}
        onRemove={() => focus(editor.remove(row.key))}
      >
        <Button variant="ghost" size="icon-xs" aria-label={`${label} options`} className="text-muted-foreground">
          <MoreHorizontal aria-hidden="true" />
        </Button>
      </LineMenu>
    </li>
  );
}
