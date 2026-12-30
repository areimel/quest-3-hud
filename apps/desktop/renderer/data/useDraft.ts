import { useEffect, useLayoutEffect, useRef, useState } from "react";
import { useLatest } from "../hooks/useLatest";
import { createDraft, keptCaret, type Commit } from "./draftCore";

export interface Draft<T> {
  value: T;
  set(value: T): void;
  /** Spread on the field, so incoming data never overwrites what is being typed. A focused field
   *  with nothing unsaved does show a new stored value, keeping its caret. */
  bind: { onFocus(): void; onBlur(): void };
  /** Saves now, e.g. on Enter or when a slider is let go. */
  flush(): void;
}

interface Caret {
  field: HTMLInputElement | HTMLTextAreaElement;
  text: string;
  start: number;
  end: number;
}

/** The selection in the focused text field; null for sliders and other controls. */
function readCaret(): Caret | null {
  const field = document.activeElement;
  if (!(field instanceof HTMLInputElement || field instanceof HTMLTextAreaElement)) return null;
  const { value: text, selectionStart: start, selectionEnd: end } = field;
  return start === null || end === null ? null : { field, text, start, end };
}

/**
 * A field that saves `delayMs` after the last change. Pass `mutation.run`'s promise back from
 * `commit`. When the same component edits another item, give it `key={id}`.
 */
export function useDraft<T>(value: T, commit: Commit<T>, { delayMs = 300 } = {}): Draft<T> {
  const [draft, setDraft] = useState(value);
  const caret = useRef<Caret | null>(null);
  const [core] = useState(() => createDraft({
    value,
    delayMs,
    onChange: (next: T, external?: boolean) => {
      // The browser puts the caret at the end when a field's text is replaced.
      if (external && core.focused()) caret.current = readCaret();
      setDraft(() => next);
    },
  }));
  const latest = useLatest(commit);
  useLayoutEffect(() => {
    const kept = caret.current;
    caret.current = null;
    if (!kept || document.activeElement !== kept.field) return;
    const { field, text, start, end } = kept;
    field.setSelectionRange(keptCaret(text, field.value, start), keptCaret(text, field.value, end));
  }, [draft]);
  useEffect(() => core.incoming(value), [core, JSON.stringify(value)]);
  useEffect(() => () => core.flush(), [core]);   // leaving the screen saves what is waiting
  return {
    value: draft,
    set: (next) => core.set(next, latest.current),
    bind: { onFocus: core.focus, onBlur: core.blur },
    flush: core.flush,
  };
}
