// One list being edited. A change shows at once and is sent in order, one at a time; before each
// the list is read again, so that an edit made in the headset is not overwritten by position.
// Stored lines are taken back in once nothing is waiting. Pure: the operations are passed in.
import type { NoteLine } from "@quest3hud/schema/documents/notes";
import { joined } from "@quest3hud/schema/text";
import { alike, findLine, reconcile, storedIndex, toRow, type NewKey, type Row } from "./rows.ts";

/** Each resolves undefined (or false) when it could not be done; the message is already shown. */
export interface LineApi {
  read(): Promise<readonly NoteLine[] | undefined>;
  add(index: number, text: string, isCheckbox: boolean): Promise<unknown>;
  set(index: number, patch: { text?: string; isCheckbox?: boolean }): Promise<unknown>;
  toggle(index: number): Promise<unknown>;
  move(index: number, toIndex: number): Promise<unknown>;
  remove(index: number): Promise<unknown>;
  clearDone(): Promise<unknown>;
}

/** The line to put the cursor in, and where in it. */
export interface Focus {
  key: string;
  caret: number | "end";
}

export interface EditorOptions {
  lines: readonly NoteLine[];
  api: LineApi;
  maxLines: number;
  maxLength: number;
  newKey: NewKey;
}

export function createEditor({ lines, api, maxLines, maxLength, newKey }: EditorOptions) {
  let rows: readonly Row[] = lines.map((line) => toRow(line, newKey()));
  const listeners = new Set<() => void>();
  let chain: Promise<void> = Promise.resolve();
  let waiting = 0;

  function show(next: readonly Row[]): void {
    if (next === rows) return;
    rows = next;
    for (const listener of [...listeners]) listener();
  }

  function send(job: (fresh: readonly NoteLine[]) => Promise<unknown> | undefined): void {
    waiting++;
    chain = chain.then(async () => {
      try {
        const fresh = await api.read();
        if (fresh) await job(fresh);
      } finally {
        if (--waiting === 0) {
          const stored = await api.read();
          if (stored && waiting === 0) show(reconcile(rows, stored, newKey));
        }
      }
    }).catch(() => {});
  }

  const indexOf = (key: string): number => rows.findIndex((row) => row.key === key);
  const replace = (key: string, patch: Partial<Row>): void =>
    show(rows.map((row) => (row.key === key ? { ...row, ...patch } : row)));

  /** Whether no other stored row reads the same as this one. */
  const unique = (line: Row): boolean => !rows.some((row) => row.saved && row.key !== line.key && alike(row, line));

  /** Sends a change to a stored line, found again by what it held before; skipped if that is unsure. */
  function sendFor(before: Row, job: (index: number, fresh: readonly NoteLine[]) => Promise<unknown> | undefined): void {
    const hint = storedIndex(rows, before.key);
    const only = unique(before);
    send((fresh) => {
      const index = findLine(fresh, before, hint, only);
      return index < 0 ? undefined : job(index, fresh);
    });
  }

  function sendAdd(key: string): void {
    const at = indexOf(key);
    const row = rows[at]!;
    const previous = rows.slice(0, at).findLast((other) => other.saved);
    const hint = storedIndex(rows, key);
    const only = previous !== undefined && unique(previous);
    send((fresh) => {
      const found = previous ? findLine(fresh, previous, hint - 1, only) : -1;
      return api.add(found >= 0 ? found + 1 : Math.min(hint, fresh.length), row.text, row.isCheckbox);
    });
  }

  const blank = (isCheckbox: boolean): Row => ({ key: newKey(), text: "", isCheckbox, done: false, saved: false });

  return {
    rows: (): readonly Row[] => rows,
    subscribe(listener: () => void): () => void {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
    /** The stored lines, each time they are read; ignored while changes of ours are on the way. */
    incoming(stored: readonly NoteLine[]): void {
      if (waiting === 0) show(reconcile(rows, stored, newKey));
    },
    /** Saves a line's text. False if it is blank, which is not stored. */
    setText(key: string, value: string): boolean {
      const row = rows[indexOf(key)];
      if (!row) return true;
      const text = joined(value, maxLength);
      if (!text) return false;
      if (text === row.text) return true;
      replace(key, { text, saved: true });
      if (row.saved) sendFor(row, (index) => api.set(index, { text }));
      else sendAdd(key);
      return true;
    },
    /** A line got the cursor: a blank new line left elsewhere goes. */
    focused(key: string): void {
      if (rows.some((row) => !row.saved && row.key !== key)) show(rows.filter((row) => row.saved || row.key === key));
    },
    /** A new blank line below `after`, or at the end. Null when the list is full. */
    insertBelow(after: string | null): Focus | null {
      const source = after === null ? rows.at(-1) : rows[indexOf(after)];
      if (source && !source.saved) return { key: source.key, caret: "end" };
      const kept = rows.filter((row) => row.saved);
      if (kept.length >= maxLines) return null;
      const at = source ? kept.findIndex((row) => row.key === source.key) + 1 : kept.length;
      const row = blank(source?.isCheckbox ?? true);
      show(kept.toSpliced(at, 0, row));
      return { key: row.key, caret: 0 };
    },
    /** Stored lines with these texts below `after`, as far as the list has room. */
    insertLines(after: string, texts: readonly string[]): string[] {
      let previous = indexOf(after);
      const source = rows[previous];
      if (!source) return [];
      return texts.slice(0, Math.max(0, maxLines - rows.length)).map((text) => {
        const row: Row = { ...blank(source.isCheckbox), text: joined(text, maxLength), saved: true };
        show(rows.toSpliced(++previous, 0, row));
        sendAdd(row.key);
        return row.key;
      });
    },
    /** Removes a line. The cursor goes to the end of the line above, else to the start of the next. */
    remove(key: string): Focus | null {
      const at = indexOf(key);
      const row = rows[at];
      if (!row) return null;
      if (row.saved) sendFor(row, (index) => api.remove(index));
      show(rows.toSpliced(at, 1));
      const above = rows[at - 1];
      if (above) return { key: above.key, caret: "end" };
      return rows[0] ? { key: rows[0].key, caret: 0 } : null;
    },
    /** Moves a line to another position among the rows. */
    move(key: string, to: number): void {
      const at = indexOf(key);
      const row = rows[at];
      if (!row || to === at || to < 0 || to >= rows.length) return;
      const from = storedIndex(rows, key);
      const next = rows.toSpliced(at, 1).toSpliced(to, 0, row);
      const target = storedIndex(next, key);
      if (row.saved && target !== from) {
        sendFor(row, (index, fresh) => api.move(index, Math.max(0, Math.min(fresh.length - 1, index + target - from))));
      }
      show(next);
    },
    setCheckbox(key: string, isCheckbox: boolean): void {
      const row = rows[indexOf(key)];
      if (!row || row.isCheckbox === isCheckbox) return;
      replace(key, { isCheckbox, done: false });
      if (row.saved) sendFor(row, (index) => api.set(index, { isCheckbox }));
    },
    setDone(key: string, done: boolean): void {
      const row = rows[indexOf(key)];
      if (!row?.saved || !row.isCheckbox || row.done === done) return;
      replace(key, { done });
      // Toggling a line the headset has already set this way would undo it.
      sendFor(row, (index, fresh) => (fresh[index]!.done === done ? undefined : api.toggle(index)));
    },
    clearDone(): void {
      show(rows.filter((row) => !(row.isCheckbox && row.done)));
      send(() => api.clearDone());
    },
    /** Resolves when everything sent so far is done. */
    idle: (): Promise<void> => chain,
  };
}

export type Editor = ReturnType<typeof createEditor>;
