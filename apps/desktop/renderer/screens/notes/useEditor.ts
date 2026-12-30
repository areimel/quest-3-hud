import { useCallback, useEffect, useLayoutEffect, useRef, useState, useSyncExternalStore } from "react";
import { toast } from "sonner";
import { limits } from "@quest3hud/schema/contract";
import type { NoteLine } from "@quest3hud/schema/documents/notes";
import { invokeOp, useMutation } from "../../data/ops";
import { createEditor, type Focus } from "./editorCore";

let keys = 0;
const newKey = (): string => `line-${++keys}`;

/** The editor of one list; mount with `key={listId}`, once its lines are read. */
export function useEditor(listId: string, lines: readonly NoteLine[]) {
  const add = useMutation("notes.addLine");
  const set = useMutation("notes.setLine");
  const toggle = useMutation("notes.toggleLine");
  const move = useMutation("notes.moveLine");
  const remove = useMutation("notes.removeLine");
  const clearDone = useMutation("notes.clearDone");

  const [editor] = useState(() => createEditor({
    lines,
    newKey,
    maxLines: limits.notes.maxLinesPerList,
    maxLength: limits.notes.maxLineLength,
    api: {
      read: () => invokeOp("notes.get", { listId }).then(
        (list) => list.lines,
        (error: Error) => { toast.error(error.message, { id: error.message }); return undefined; },
      ),
      add: (index, text, isCheckbox) => add.run({ listId, index, text, isCheckbox }),
      set: (index, patch) => set.run({ listId, index, ...patch }),
      toggle: (index) => toggle.run({ listId, index }),
      move: (index, toIndex) => move.run({ listId, index, toIndex }),
      remove: (index) => remove.run({ listId, index }),
      clearDone: () => clearDone.run({ listId }),
    },
  }));
  useEffect(() => editor.incoming(lines), [editor, lines]);
  const rows = useSyncExternalStore(editor.subscribe, editor.rows);

  // The cursor is placed after the render that shows the line.
  const fields = useRef(new Map<string, HTMLInputElement>());
  const [wanted, focus] = useState<Focus | null>(null);
  useLayoutEffect(() => {
    const field = wanted && fields.current.get(wanted.key);
    if (!field) return;
    const at = wanted.caret === "end" ? field.value.length : Math.min(wanted.caret, field.value.length);
    field.focus();
    field.setSelectionRange(at, at);
  }, [wanted]);
  const register = useCallback((key: string, field: HTMLInputElement | null) => {
    if (field) fields.current.set(key, field);
    else fields.current.delete(key);
  }, []);

  return { editor, rows, focus, register };
}
