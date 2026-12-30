// Note lists and their lines (protocol 5.4), with the rules of NotesBook.cs.
import { limits } from "@quest3hud/schema/contract";
import { noteListSchema } from "@quest3hud/schema/documents/notes";
import type { NoteLine, NoteList } from "@quest3hud/schema/documents/notes";
import { noteListId } from "@quest3hud/schema/text";
import { z } from "zod";
import { confirmation } from "./confirmation.ts";
import type { DocumentStore } from "./context.ts";
import { OpError } from "./errors.ts";
import {
  cleanLineText,
  cleanListName,
  findByName,
  listChange,
  readLists,
  resolveList,
  saveList,
} from "./notes/book.ts";
import { retargetProfiles } from "./notes/references.ts";
import { defineOp, defineOps } from "./types.ts";

const { maxLinesPerList, maxLineLength, maxNameLength } = limits.notes;

const listId = z.string().min(1).describe("The list's id, or its name");
const lineIndex = z.int().min(0).describe("The line's position in the list, counting from 0");
const listName = z
  .string()
  .describe(`The list's name, unique ignoring case; cut to ${maxNameLength} characters`);

function requireFreeName(lists: readonly NoteList[], name: string, own?: NoteList): string {
  const cleaned = cleanListName(name);
  if (!cleaned) throw new OpError("refused", "A list needs a name.");
  const holder = findByName(lists, cleaned);
  if (holder && holder.id !== own?.id) {
    throw new OpError("refused", `There is already a list called "${holder.name}".`);
  }
  return cleaned;
}

function lineAt(list: NoteList, index: number): NoteLine {
  const line = list.lines[index];
  if (!line) {
    throw new OpError("not_found", `The list "${list.name}" has no line at index ${index}.`);
  }
  return line;
}

function requireCheckbox(line: NoteLine): void {
  if (!line.isCheckbox) throw new OpError("refused", "Only a tick-box line can be ticked.");
}

const listTitle = (list: NoteList): string => `the list "${list.name}" (${list.id})`;

const isTicked = (line: NoteLine): boolean => line.isCheckbox && line.done;

async function readList(store: DocumentStore, idOrName: string): Promise<NoteList> {
  return resolveList(await readLists(store), idOrName);
}

async function deletableList(store: DocumentStore, idOrName: string): Promise<NoteList> {
  const lists = await readLists(store);
  const list = resolveList(lists, idOrName);
  if (lists.length <= 1) throw new OpError("refused", "The last list cannot be deleted.");
  return list;
}

const summarySchema = z.object({
  id: z.string(),
  name: z.string(),
  lineCount: z.int(),
  /** Tick-box lines not yet ticked. */
  openCount: z.int(),
});

export const notesOps = defineOps(
  defineOp({
    name: "notes.lists",
    summary: "List every note list with its id, name and line counts, to find which list to use.",
    input: z.object({}),
    output: z.object({ lists: z.array(summarySchema) }),
    mutates: false,
    destructive: false,
    async run(ctx) {
      const lists = await readLists(ctx.store);
      return {
        lists: lists.map(({ id, name, lines }) => ({
          id,
          name,
          lineCount: lines.length,
          openCount: lines.filter((line) => line.isCheckbox && !line.done).length,
        })),
      };
    },
  }),

  defineOp({
    name: "notes.get",
    summary: "Read one note list and all its lines, with the index of each line being its position.",
    input: z.object({ listId }),
    output: noteListSchema,
    mutates: false,
    destructive: false,
    async run(ctx, input) {
      return resolveList(await readLists(ctx.store), input.listId);
    },
  }),

  defineOp({
    name: "notes.createList",
    summary: "Create a new empty note list with a name no other list has.",
    input: z.object({ name: listName }),
    output: noteListSchema,
    mutates: true,
    destructive: false,
    async run(ctx, input) {
      const lists = await readLists(ctx.store);
      const name = requireFreeName(lists, input.name);
      const id = noteListId(name, lists.map((list) => list.id));
      return saveList(ctx.store, { id, name, lines: [] });
    },
  }),

  defineOp({
    name: "notes.renameList",
    summary: "Rename a note list, also updating the HUD profiles that show it.",
    input: z.object({ listId, name: listName }),
    output: noteListSchema,
    mutates: true,
    destructive: false,
    async run(ctx, input) {
      const lists = await readLists(ctx.store);
      const list = resolveList(lists, input.listId);
      const name = requireFreeName(lists, input.name, list);
      if (name === list.name) return list;
      const renamed = { ...list, name };
      // One commit, so that the list and the profiles reach the headset together.
      await ctx.store.commit([
        listChange(renamed),
        ...(await retargetProfiles(ctx.store, list.name, name)),
      ]);
      return renamed;
    },
  }),

  defineOp({
    name: "notes.deleteList",
    summary: "Delete a whole note list and its lines; the last remaining list cannot be deleted.",
    input: z.object({ listId }),
    output: noteListSchema,
    mutates: true,
    destructive: true,
    async confirm(ctx, input) {
      const list = await deletableList(ctx.store, input.listId);
      const count = `${list.lines.length} ${list.lines.length === 1 ? "line" : "lines"}`;
      return confirmation(`${listTitle(list)}, ${count}`, { listId: list.id }, list);
    },
    async run(ctx, input) {
      const list = await deletableList(ctx.store, input.listId);
      await ctx.store.commit([{ id: `notes/${list.id}`, deleted: true }]);
      return list;
    },
  }),

  defineOp({
    name: "notes.addLine",
    summary: "Add a to-do item or a plain text line to a note list.",
    input: z.object({
      listId,
      text: z.string().describe(`The line, cut to ${maxLineLength} characters`),
      isCheckbox: z
        .boolean()
        .default(true)
        .describe("True for a to-do item with a tick box, false for plain text"),
      index: lineIndex.optional().describe("Where to insert, counting from 0; the end if left out"),
    }),
    output: noteListSchema,
    mutates: true,
    destructive: false,
    async run(ctx, input) {
      const list = resolveList(await readLists(ctx.store), input.listId);
      const text = cleanLineText(input.text);
      if (!text) throw new OpError("refused", "The line has no text.");
      if (list.lines.length >= maxLinesPerList) {
        throw new OpError("refused", `The list is full: it holds at most ${maxLinesPerList} lines.`);
      }
      const index = input.index ?? list.lines.length;
      if (index > list.lines.length) {
        throw new OpError("not_found", `The list "${list.name}" has no position ${index}.`);
      }
      const line = { text, isCheckbox: input.isCheckbox, done: false };
      return saveList(ctx.store, { ...list, lines: list.lines.toSpliced(index, 0, line) });
    },
  }),

  defineOp({
    name: "notes.setLine",
    summary: "Change the text, tick box or done state of one line.",
    input: z.object({
      listId,
      index: lineIndex,
      text: z
        .string()
        .optional()
        .describe(`New text, cut to ${maxLineLength} characters; cannot be blank`),
      isCheckbox: z.boolean().optional().describe("Whether the line has a tick box"),
      done: z.boolean().optional().describe("Whether it is ticked; only for tick-box lines"),
    }),
    output: noteListSchema,
    mutates: true,
    destructive: false,
    async run(ctx, input) {
      const list = resolveList(await readLists(ctx.store), input.listId);
      const current = lineAt(list, input.index);
      const text = input.text === undefined ? current.text : cleanLineText(input.text);
      // Removing a line is notes.removeLine, which asks first where a surface confirms.
      if (!text) throw new OpError("invalid", "A line cannot be blank. Remove it instead.");
      const line = {
        text,
        isCheckbox: input.isCheckbox ?? current.isCheckbox,
        done: input.done ?? current.done,
      };
      if (input.done) requireCheckbox(line);
      return saveList(ctx.store, { ...list, lines: list.lines.with(input.index, line) });
    },
  }),

  defineOp({
    name: "notes.toggleLine",
    summary: "Tick an unticked to-do line, or untick a ticked one.",
    input: z.object({ listId, index: lineIndex }),
    output: noteListSchema,
    mutates: true,
    destructive: false,
    async run(ctx, input) {
      const list = resolveList(await readLists(ctx.store), input.listId);
      const line = lineAt(list, input.index);
      requireCheckbox(line);
      const lines = list.lines.with(input.index, { ...line, done: !line.done });
      return saveList(ctx.store, { ...list, lines });
    },
  }),

  defineOp({
    name: "notes.moveLine",
    summary: "Move a line to another position in the same note list.",
    input: z.object({
      listId,
      index: lineIndex,
      toIndex: lineIndex.describe("The position it should end up at, counting from 0"),
    }),
    output: noteListSchema,
    mutates: true,
    destructive: false,
    async run(ctx, input) {
      const list = resolveList(await readLists(ctx.store), input.listId);
      const line = lineAt(list, input.index);
      lineAt(list, input.toIndex);
      const lines = list.lines.toSpliced(input.index, 1).toSpliced(input.toIndex, 0, line);
      return saveList(ctx.store, { ...list, lines });
    },
  }),

  defineOp({
    name: "notes.removeLine",
    summary: "Remove one line from a note list.",
    input: z.object({ listId, index: lineIndex }),
    output: noteListSchema,
    mutates: true,
    destructive: true,
    async confirm(ctx, input) {
      const list = await readList(ctx.store, input.listId);
      const line = lineAt(list, input.index);
      return confirmation(
        `line ${input.index + 1} of ${listTitle(list)}: "${line.text}"`,
        { listId: list.id, index: input.index },
        [list.id, list.name, input.index, line],
      );
    },
    async run(ctx, input) {
      const list = await readList(ctx.store, input.listId);
      lineAt(list, input.index);
      return saveList(ctx.store, { ...list, lines: list.lines.toSpliced(input.index, 1) });
    },
  }),

  defineOp({
    name: "notes.clearDone",
    summary: "Remove every ticked line from a note list.",
    input: z.object({ listId }),
    output: noteListSchema,
    mutates: true,
    destructive: true,
    async confirm(ctx, input) {
      const list = await readList(ctx.store, input.listId);
      const ticked = list.lines.filter(isTicked);
      const shown = ticked.slice(0, 3).map((line) => `"${line.text}"`).join(", ");
      const more = ticked.length > 3 ? ` and ${ticked.length - 3} more` : "";
      const count = `${ticked.length} ticked ${ticked.length === 1 ? "line" : "lines"}`;
      return confirmation(
        `${count} from ${listTitle(list)}${ticked.length ? `: ${shown}${more}` : ""}`,
        { listId: list.id },
        [list.id, list.name, list.lines.length, ticked],
      );
    },
    async run(ctx, input) {
      const list = await readList(ctx.store, input.listId);
      const lines = list.lines.filter((line) => !isTicked(line));
      return saveList(ctx.store, { ...list, lines });
    },
  }),
);
