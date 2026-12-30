// Pasting several lines of text into one line. Pure.
import { trim, truncate } from "@quest3hud/schema/text";

const BREAK = /\r\n|[\r\n\u0085\u2028\u2029]/;

export interface PastePlan {
  /** The new text of the line pasted into. */
  head: string;
  /** Texts of the new lines below it. */
  rest: string[];
  /** Where the cursor ends up: line 0 is `head`, line n is `rest[n - 1]`. */
  line: number;
  caret: number;
  /** Pasted lines left out because the list is full. */
  dropped: number;
  /** Lines cut to the line limit. */
  shortened: number;
}

export interface PasteTarget {
  /** The line's text before and after the selection being replaced. */
  before: string;
  after: string;
  /** How many more lines the list can take. */
  room: number;
  maxLength: number;
}

/** Null for text without a line break: the field handles that itself. */
export function planPaste(text: string, { before, after, room, maxLength }: PasteTarget): PastePlan | null {
  if (!BREAK.test(text)) return null;
  const parts = text.split(BREAK).map(trim).filter((part) => part.length > 0);
  if (parts.length === 0) return null;
  const all = [before + parts[0], ...parts.slice(1)];
  const kept = all.slice(0, 1 + Math.max(0, room));
  let shortened = 0;
  const cut = (value: string, length: number): string => {
    if (value.length <= length) return value;
    shortened++;
    return truncate(value, length);
  };
  const lines = kept.map((value) => cut(value, maxLength));
  const last = lines.length - 1;
  const line = last;
  let caret = lines[last]!.length;
  // What followed the cursor is the line's own text, so it is never dropped.
  if (trim(after)) {
    if (lines[last]!.length + after.length <= maxLength) lines[last] += after;
    else if (lines.length <= room) lines.push(trim(after));
    else {
      const start = cut(lines[last]!, maxLength - after.length);
      caret = start.length;
      lines[last] = start + after;
    }
  }
  return { head: lines[0]!, rest: lines.slice(1), line, caret, dropped: all.length - kept.length, shortened };
}

/** What to tell the writer about a paste that did not fit; null if all of it did. */
export function pasteNotice({ dropped, shortened }: PastePlan, maxLines: number, maxLength: number): string | null {
  const notes: string[] = [];
  if (dropped) notes.push(`${dropped} ${dropped === 1 ? "line was" : "lines were"} left out: a list holds ${maxLines} lines.`);
  if (shortened) notes.push(`${shortened} ${shortened === 1 ? "line was" : "lines were"} cut to ${maxLength} characters.`);
  return notes.length ? notes.join(" ") : null;
}
