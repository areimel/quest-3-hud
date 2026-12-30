// Counts and names shown around the lists. Pure.
import type { NoteLine } from "@quest3hud/schema/documents/notes";
import { equalsIgnoreCase, joined } from "@quest3hud/schema/text";

export function ticks(lines: readonly NoteLine[]): { done: number; total: number } {
  const boxes = lines.filter((line) => line.isCheckbox);
  return { done: boxes.filter((line) => line.done).length, total: boxes.length };
}

/** Under a list's name: ticked of all tick boxes, or the number of lines when there are none. */
export function listCount(lines: readonly NoteLine[]): string {
  const { done, total } = ticks(lines);
  if (total) return `${done}/${total} done`;
  return `${lines.length} ${lines.length === 1 ? "line" : "lines"}`;
}

/** The character count, once a line is in the last fifth of its limit; otherwise null. */
export function lengthHint(length: number, maxLength: number): string | null {
  return length >= maxLength * 0.8 ? `${length}/${maxLength}` : null;
}

/** Why a list cannot take this name; null if it can. */
export function nameProblem(
  name: string,
  ownId: string,
  lists: readonly { id: string; name: string }[],
  maxLength: number,
): string | null {
  const cleaned = joined(name, maxLength);
  if (!cleaned) return "A list needs a name.";
  const holder = lists.find((list) => list.id !== ownId && equalsIgnoreCase(list.name, cleaned));
  return holder ? `There is already a list called "${holder.name}".` : null;
}
