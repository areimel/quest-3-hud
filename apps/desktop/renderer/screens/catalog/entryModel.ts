// A scan's editable text: the details box, the proposed description and the notes. Pure.
import { limits } from "@quest3hud/schema/contract";
import { cleanScanDescription, type ScanDescription } from "@quest3hud/schema/documents/scan";
import { block, truncate } from "@quest3hud/schema/text";

const { maxDetails, maxDetailLength } = limits.scanDescription;

/** Holds the details box, one detail per line, to what the headset keeps. */
export function clampDetails(text: string): string {
  return text.split("\n").slice(0, maxDetails).map((line) => line.slice(0, maxDetailLength)).join("\n");
}

export const detailLines = (text: string): string[] => text.split("\n").map((l) => l.trim()).filter(Boolean);

export const hasDescription = (d: ScanDescription): boolean => Boolean(d.name || d.category || d.summary || d.details.length);

export interface FieldChange {
  key: keyof ScanDescription;
  label: string;
  current: string;
  proposed: string;
  changed: boolean;
}

const FIELDS = [["name", "Name"], ["category", "Category"], ["summary", "Summary"], ["details", "Details"]] as const;
const asText = (value: string | string[]): string => (Array.isArray(value) ? value.join("\n") : value);

export function compareDescriptions(current: ScanDescription, proposed: ScanDescription): FieldChange[] {
  const next = cleanScanDescription(proposed);
  return FIELDS.map(([key, label]) => {
    const before = asText(current[key]);
    const after = asText(next[key]);
    return { key, label, current: before, proposed: after, changed: before !== after };
  });
}

export interface Appended {
  notes: string;
  shortened: boolean;
}

/** The notes with `addition` on a new line, cut to the limit; null when nothing of it would fit. */
export function appendToNotes(notes: string, addition: string): Appended | null {
  const max = limits.scanNotesMaxLength;
  const before = block(notes, max);
  const extra = block(addition, Number.MAX_SAFE_INTEGER);
  const separator = before ? "\n" : "";
  const fitted = truncate(extra, max - before.length - separator.length);
  return fitted ? { notes: before + separator + fitted, shortened: fitted !== extra } : null;
}

/** The most `ai.askScan` takes; a test holds this to the operation's schema, which exports no number. */
export const maxQuestionLength = 1000;
