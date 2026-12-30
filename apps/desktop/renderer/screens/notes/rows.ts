// The editor's rows: the stored lines with a stable key each, plus the blank line being started,
// which is not stored (an operation refuses blank text). Pure.
import type { NoteLine } from "@quest3hud/schema/documents/notes";

export interface Row extends NoteLine {
  key: string;
  /** False for a new line that has no text yet. */
  saved: boolean;
}

export type NewKey = () => string;

export const toRow = (line: NoteLine, key: string): Row => ({ ...line, key, saved: true });

export const alike = (a: NoteLine, b: NoteLine): boolean => a.text === b.text && a.isCheckbox === b.isCheckbox;

/** Where the row's line is (or would be) in the stored list: the number of stored rows before it. */
export function storedIndex(rows: readonly Row[], key: string): number {
  let count = 0;
  for (const row of rows) {
    if (row.key === key) return count;
    if (row.saved) count++;
  }
  return count;
}

/**
 * The position of `expected` in a freshly read list: at `hint` if that line still matches, else the
 * only line that does. -1 if it is gone or there is no telling which it is, so that a change is
 * never applied to a guess. A line that was `unique` by its text may have been ticked elsewhere.
 */
export function findLine(lines: readonly NoteLine[], expected: NoteLine, hint: number, unique = false): number {
  const where = (test: (line: NoteLine) => boolean): number[] => lines.flatMap((line, i) => (test(line) ? [i] : []));
  const exact = where((line) => alike(line, expected) && line.done === expected.done);
  if (exact.includes(hint)) return hint;
  const found = exact.length > 0 || !unique ? exact : where((line) => alike(line, expected));
  return found.length === 1 ? found[0]! : -1;
}

/** The longest run of lines both sides have in the same order, as old index by new index. */
function commonOrder(old: readonly Row[], lines: readonly NoteLine[]): Map<number, number> {
  const length = Array.from({ length: old.length + 1 }, () => new Array<number>(lines.length + 1).fill(0));
  for (let i = old.length - 1; i >= 0; i--) {
    for (let j = lines.length - 1; j >= 0; j--) {
      length[i]![j] = alike(old[i]!, lines[j]!)
        ? length[i + 1]![j + 1]! + 1
        : Math.max(length[i + 1]![j]!, length[i]![j + 1]!);
    }
  }
  const pairs = new Map<number, number>();
  for (let i = 0, j = 0; i < old.length && j < lines.length;) {
    if (alike(old[i]!, lines[j]!)) pairs.set(j++, i++);
    else if (length[i + 1]![j]! >= length[i]![j + 1]!) i++;
    else j++;
  }
  return pairs;
}

/**
 * Takes a newly read list into the rows. A line keeps its key when it is unchanged, moved or
 * edited in place, so that the field being typed in stays mounted. Returns `rows` itself when
 * nothing differs.
 */
export function reconcile(rows: readonly Row[], lines: readonly NoteLine[], newKey: NewKey): readonly Row[] {
  const old = rows.filter((row) => row.saved);
  const pairs = commonOrder(old, lines);
  const used = new Set(pairs.values());
  const claim = (j: number, i: number) => {
    if (i < 0 || i >= old.length || used.has(i) || pairs.has(j)) return;
    pairs.set(j, i);
    used.add(i);
  };
  lines.forEach((line, j) => claim(j, old.findIndex((row, i) => !used.has(i) && alike(row, line))));
  lines.forEach((_, j) => claim(j, j));

  const next: Row[] = lines.map((line, j) => {
    const i = pairs.get(j);
    return toRow(line, i === undefined ? newKey() : old[i]!.key);
  });
  rows.forEach((row, at) => {
    if (row.saved) return;
    const before = rows[at - 1];
    const anchor = before ? next.findIndex((other) => other.key === before.key) : -1;
    next.splice(anchor >= 0 ? anchor + 1 : Math.min(at, next.length), 0, row);
  });

  const unchanged = next.length === rows.length && next.every((row, i) => {
    const was = rows[i]!;
    return row.key === was.key && alike(row, was) && row.done === was.done;
  });
  return unchanged ? rows : next;
}
