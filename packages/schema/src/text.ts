// Ports of apps/vr/Assets/Hud/Core/Text/LineText.cs and the tag rule of ScanCatalog.cs.
// Lengths are UTF-16 code units, as in C#.
import { contract, limits } from "./contract.ts";

// C# white space. JavaScript's trim() keeps U+0085 and removes U+FEFF, so it cannot be used.
const SPACE = "[\\u0009-\\u000D\\u0020\\u0085\\u00A0\\u1680\\u2000-\\u200A\\u2028\\u2029\\u202F\\u205F\\u3000]";
const LEADING_SPACE = new RegExp(`^${SPACE}+`);
const ONE_SPACE = new RegExp(`^${SPACE}$`);
const LINE_BREAK = /[\r\n\u0085\u2028\u2029]/;

/** `string.TrimEnd()`. */
export function trimEnd(text: string): string {
  let end = text.length;
  while (end > 0 && ONE_SPACE.test(text.charAt(end - 1))) end--;
  return text.slice(0, end);
}

/** `string.Trim()`. */
export function trim(text: string): string {
  return trimEnd(text.replace(LEADING_SPACE, ""));
}

/** C# "Cut": at the limit, one unit earlier if that would split a surrogate pair, then trim the end. */
export function truncate(text: string, maxLength: number): string {
  if (text.length <= maxLength) return text;
  if (maxLength <= 0) return "";
  const last = text.charCodeAt(maxLength - 1);
  const splitsPair = last >= 0xd800 && last <= 0xdbff;
  return trimEnd(text.slice(0, splitsPair ? maxLength - 1 : maxLength));
}

/** One line: each line of the text is trimmed, blank ones dropped, the rest joined by spaces. */
export function joined(text: string, maxLength: number): string {
  const kept = text.split(LINE_BREAK).map(trim).filter((part) => part.length > 0);
  return truncate(kept.join(" "), maxLength);
}

/** One line: every CR and LF becomes a space, with the spacing inside otherwise kept. */
export function flat(text: string, maxLength: number): string {
  return truncate(trim(text.replace(/[\r\n]/g, " ")), maxLength);
}

/** Several lines: line breaks are kept (as "\n") and the text as a whole is trimmed. */
export function block(text: string, maxLength: number): string {
  const lines = text.replace(/\r\n/g, "\n").split(LINE_BREAK);
  return truncate(trim(lines.join("\n")), maxLength);
}

/**
 * `ToLowerInvariant()`: one character at a time, so that no context rule (Greek final
 * sigma) applies and U+0130 does not become two characters.
 */
export function lowerInvariant(text: string): string {
  return Array.from(text, (char) => (char === "\u0130" ? "i" : char.toLowerCase())).join("");
}

/** The key under which `StringComparison.OrdinalIgnoreCase` treats two strings as equal. */
export function foldCase(text: string): string {
  return Array.from(text, (char) => {
    const upper = char.toUpperCase();
    return upper.length === char.length ? upper : char;
  }).join("");
}

export function equalsIgnoreCase(a: string, b: string): boolean {
  return foldCase(a) === foldCase(b);
}

/**
 * Lowercase, each run of characters outside a-z and 0-9 as one "-", no "-" at either end,
 * at most `maxLength` long; `fallback` if nothing is left.
 */
export function slug(text: string, maxLength: number, fallback: string): string {
  const dashed = lowerInvariant(text)
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-/, "")
    .slice(0, maxLength)
    .replace(/-+$/, "");
  return dashed.length > 0 ? dashed : fallback;
}

/**
 * The text itself if free, else with 2, 3, ... appended after `separator`, shortening the
 * text so that the whole stays within `maxLength`.
 */
export function unique(
  text: string,
  separator: string,
  maxLength: number,
  taken: (candidate: string) => boolean,
): string {
  let candidate = text;
  for (let n = 2; taken(candidate); n++) {
    const suffix = `${separator}${n}`;
    candidate = truncate(text, maxLength - suffix.length) + suffix;
  }
  return candidate;
}

function takenIgnoringCase(values: Iterable<string>): (candidate: string) => boolean {
  const folded = new Set(Array.from(values, foldCase));
  return (candidate) => folded.has(foldCase(candidate));
}

/** The id for a new note list, given the ids of the live lists (contract `noteListIds`). */
export function noteListId(name: string, takenIds: Iterable<string>): string {
  const { maxSlugLength, fallback } = contract.noteListIds;
  const stem = slug(name, maxSlugLength, fallback);
  return unique(stem, "-", Number.MAX_SAFE_INTEGER, takenIgnoringCase(takenIds));
}

/**
 * The headset's rename of an arriving list whose name another list has (contract
 * `noteNameClash`). `takenNames` are the names of the other lists. The PC does not rename
 * arriving lists; it may use this for its own input.
 */
export function uniqueNoteListName(name: string, takenNames: Iterable<string>): string {
  return unique(name, " ", limits.notes.maxNameLength, takenIgnoringCase(takenNames));
}

/** One scan tag as stored; "" if nothing is left. */
export function cleanTag(tag: string): string {
  return lowerInvariant(flat(tag, limits.scanTagMaxLength));
}

/** Cleaned tags without empty or repeated ones, the first kept, within the cap. */
export function cleanTags(tags: readonly string[]): string[] {
  const kept = new Set<string>();
  for (const tag of tags) {
    const clean = cleanTag(tag);
    if (clean.length > 0 && kept.size < limits.scanMaxTags) kept.add(clean);
  }
  return [...kept];
}
