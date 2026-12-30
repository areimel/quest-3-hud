import { useEffect, useState } from "react";
import { useLatest } from "../hooks/useLatest";
import { createDraft, type Commit } from "./draftCore";

export interface Draft<T> {
  value: T;
  set(value: T): void;
  /** Spread on the field, so incoming data never overwrites what is being typed. */
  bind: { onFocus(): void; onBlur(): void };
  /** Saves now, e.g. on Enter or when a slider is let go. */
  flush(): void;
}

/**
 * A field that saves `delayMs` after the last change. Pass `mutation.run`'s promise back from
 * `commit`. When the same component edits another item, give it `key={id}`.
 */
export function useDraft<T>(value: T, commit: Commit<T>, { delayMs = 300 } = {}): Draft<T> {
  const [draft, setDraft] = useState(value);
  const [core] = useState(() => createDraft({ value, delayMs, onChange: (next: T) => setDraft(() => next) }));
  const latest = useLatest(commit);
  useEffect(() => core.incoming(value), [core, JSON.stringify(value)]);
  useEffect(() => () => core.flush(), [core]);   // leaving the screen saves what is waiting
  return {
    value: draft,
    set: (next) => core.set(next, latest.current),
    bind: { onFocus: core.focus, onBlur: core.blur },
    flush: core.flush,
  };
}
