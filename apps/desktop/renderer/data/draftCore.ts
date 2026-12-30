// The state behind a debounced field. It holds the text being typed, saves it after a pause, and
// lets a stored value replace it unless that would lose something typed. Pure but for timers.

/**
 * May return the save's promise. `false`, a promise that resolves `undefined` or `false`, or one
 * that rejects means the save was refused, and the stored value comes back when the field loses focus.
 */
export type Commit<T> = (value: T) => unknown;

const same = (a: unknown, b: unknown): boolean => JSON.stringify(a) === JSON.stringify(b);

/** The service trims what it saves and joins lines, so its answer may differ only in spacing. */
const spacing = (x: unknown): unknown => (typeof x === "string" ? x.replace(/\s+/g, " ").trim() : x);
const echoes = (stored: unknown, sent: unknown): boolean => same(spacing(stored), spacing(sent));

/** Where the caret belongs after the text of a field was replaced under it. */
export function keptCaret(before: string, after: string, at: number): number {
  let head = 0;
  while (head < at && head < after.length && before[head] === after[head]) head++;
  if (head === at) return at;
  let tail = 0;
  const room = Math.min(before.length, after.length) - head;
  while (tail < room && before.at(-1 - tail) === after.at(-1 - tail)) tail++;
  return at >= before.length - tail ? at + after.length - before.length : after.length - tail;
}

export function createDraft<T>(options: {
  value: T;
  delayMs: number;
  /** `external` when a stored value replaced the draft, not the user. */
  onChange(draft: T, external?: boolean): void;
}) {
  const { delayMs, onChange } = options;
  let draft = options.value;
  let stored = options.value;
  let focused = false;
  let saving = 0;
  let waiting: { value: T; commit: Commit<T>; timer: ReturnType<typeof setTimeout> } | null = null;
  let newer = false;     // a stored value arrived since the last save
  let refused = false;
  let dirty = false;     // typed, and not yet saved
  let sent: T[] = [];    // saved from this focus, and not yet read back
  let echo = false;      // the latest stored value is one of those

  function show(value: T, external?: boolean): void {
    draft = value;
    onChange(value, external);
  }

  /** Takes the stored value, unless that would lose typing or move text under the cursor. */
  function settle(): void {
    if (waiting || saving || !(newer || refused)) return;
    if (focused && (dirty || echo)) return;
    newer = refused = dirty = false;
    if (!same(draft, stored)) show(stored, true);
  }

  function flush(): void {
    if (!waiting) return;
    const { value, commit, timer } = waiting;
    clearTimeout(timer);
    waiting = null;
    if (!saving && same(value, stored)) {
      dirty = false;
      return settle();
    }
    newer = false;
    if (focused) sent.push(value);
    saving++;
    const done = (failed: boolean) => {
      saving--;
      if (!waiting) {
        refused = failed;
        dirty = failed;
      }
      settle();
    };
    let result: unknown;
    try { result = commit(value); } catch { return done(true); }
    if (result instanceof Promise) result.then((r) => done(r === undefined || r === false), () => done(true));
    else done(result === false);
  }

  return {
    get: (): T => draft,
    set(value: T, commit: Commit<T>): void {
      if (waiting) clearTimeout(waiting.timer);
      waiting = { value, commit, timer: setTimeout(flush, delayMs) };
      refused = false;
      dirty = true;
      show(value);
    },
    /** The stored value, each time it is read again. */
    incoming(value: T): void {
      if (same(value, stored)) return;
      stored = value;
      newer = true;
      const read = sent.findIndex((mine) => echoes(value, mine));
      echo = read >= 0;
      if (echo) sent = sent.slice(read + 1);
      settle();
    },
    focused: (): boolean => focused,
    focus(): void { focused = true; },
    blur(): void {
      focused = echo = false;
      sent = [];
      flush();
      settle();
    },
    flush,
  };
}
