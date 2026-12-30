// The state behind a debounced field. It holds the text being typed, saves it after a pause, and
// lets a stored value replace it only when nobody is editing. Pure but for timers.

/**
 * May return the save's promise. A promise that resolves `undefined` or `false`, or rejects,
 * means the save was refused, and the stored value comes back when the field loses focus.
 */
export type Commit<T> = (value: T) => unknown;

const same = (a: unknown, b: unknown): boolean => JSON.stringify(a) === JSON.stringify(b);

export function createDraft<T>(options: { value: T; delayMs: number; onChange(draft: T): void }) {
  const { delayMs, onChange } = options;
  let draft = options.value;
  let stored = options.value;
  let focused = false;
  let saving = 0;
  let waiting: { value: T; commit: Commit<T>; timer: ReturnType<typeof setTimeout> } | null = null;
  let newer = false;     // a stored value arrived since the last save
  let refused = false;

  function show(value: T): void {
    draft = value;
    onChange(value);
  }

  /** Falls back to the stored value once nothing is being typed or saved. */
  function settle(): void {
    if (focused || waiting || saving || !(newer || refused)) return;
    newer = refused = false;
    show(stored);
  }

  function flush(): void {
    if (!waiting) return;
    const { value, commit, timer } = waiting;
    clearTimeout(timer);
    waiting = null;
    if (!saving && same(value, stored)) return settle();
    newer = false;
    saving++;
    const done = (failed: boolean) => {
      saving--;
      if (!waiting) refused = failed;
      settle();
    };
    let result: unknown;
    try { result = commit(value); } catch { return done(true); }
    if (result instanceof Promise) result.then((r) => done(r === undefined || r === false), () => done(true));
    else done(false);
  }

  return {
    get: (): T => draft,
    set(value: T, commit: Commit<T>): void {
      if (waiting) clearTimeout(waiting.timer);
      waiting = { value, commit, timer: setTimeout(flush, delayMs) };
      refused = false;
      show(value);
    },
    /** The stored value, each time it is read again. */
    incoming(value: T): void {
      if (same(value, stored)) return;
      stored = value;
      newer = true;
      settle();
    },
    focus(): void { focused = true; },
    blur(): void {
      focused = false;
      flush();
      settle();
    },
    flush,
  };
}
