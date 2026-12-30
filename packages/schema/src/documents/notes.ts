// `notes/<listId>` (protocol 5.4). The clean rules follow NotesBook.Apply.
import { z } from "zod";
import { defaults, limits } from "../contract.ts";
import { joined } from "../text.ts";
import { ANY_LINE_BREAK, lineSchema, safeIdSchema } from "./shared.ts";

const { maxLinesPerList, maxLineLength, maxNameLength, fallbackListName } = limits.notes;

// Blank names and lines pass: they are repaired by cleaning, not rejected.
export const noteLineSchema = z.object({
  text: lineSchema(maxLineLength, ANY_LINE_BREAK),
  isCheckbox: z.boolean(),
  done: z.boolean(),
});

export const noteListSchema = z.object({
  id: safeIdSchema,
  name: lineSchema(maxNameLength, ANY_LINE_BREAK),
  lines: z.array(noteLineSchema).max(maxLinesPerList),
});

export type NoteLine = z.output<typeof noteLineSchema>;
export type NoteList = z.output<typeof noteListSchema>;

/** `fallbackName` is the list's present name, used when the new name is blank. */
export function cleanNoteList(list: NoteList, fallbackName: string = fallbackListName): NoteList {
  const lines = list.lines
    .map((line) => ({
      text: joined(line.text, maxLineLength),
      isCheckbox: line.isCheckbox,
      done: line.isCheckbox && line.done,
    }))
    .filter((line) => line.text.length > 0)
    .slice(0, maxLinesPerList);
  return { id: list.id, name: joined(list.name, maxNameLength) || fallbackName, lines };
}

/** The lists a fresh install has; a new copy each call. */
export function defaultNoteLists(): NoteList[] {
  return structuredClone(defaults.notes);
}
