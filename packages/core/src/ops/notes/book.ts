// Reading and addressing the stored note lists, after NotesBook.cs.
import { limits } from "@quest3hud/schema/contract";
import { cleanNoteList } from "@quest3hud/schema/documents/notes";
import type { NoteList } from "@quest3hud/schema/documents/notes";
import { equalsIgnoreCase, joined } from "@quest3hud/schema/text";
import type { DocumentChange, DocumentStore } from "../context.ts";
import { OpError } from "../errors.ts";

/** A name as the headset would store it; "" if nothing is left. */
export const cleanListName = (name: string): string => joined(name, limits.notes.maxNameLength);

export const cleanLineText = (text: string): string => joined(text, limits.notes.maxLineLength);

/** Every list, by name ignoring case (protocol 5.4), then by id. */
export async function readLists(store: DocumentStore): Promise<NoteList[]> {
  const documents = await store.list<NoteList>("notes");
  return documents
    .map((document) => document.body)
    .sort(
      (a, b) =>
        a.name.localeCompare(b.name, "en", { sensitivity: "accent" }) || (a.id < b.id ? -1 : 1),
    );
}

export function findByName(lists: readonly NoteList[], name: string): NoteList | undefined {
  const cleaned = cleanListName(name);
  return cleaned ? lists.find((list) => equalsIgnoreCase(list.name, cleaned)) : undefined;
}

/** The list with that id, else with that name, ignoring case. */
export function resolveList(lists: readonly NoteList[], idOrName: string): NoteList {
  const found =
    lists.find((list) => equalsIgnoreCase(list.id, idOrName)) ?? findByName(lists, idOrName);
  if (!found) throw new OpError("not_found", `There is no list called "${idOrName}".`);
  return found;
}

/** The change that stores a list; the list is cleaned first. */
export function listChange(list: NoteList): DocumentChange {
  return { id: `notes/${list.id}`, body: cleanNoteList(list, list.name) };
}

/** Stores an edited list and returns it as stored. */
export async function saveList(store: DocumentStore, list: NoteList): Promise<NoteList> {
  const cleaned = cleanNoteList(list, list.name);
  await store.commit([{ id: `notes/${cleaned.id}`, body: cleaned }]);
  return cleaned;
}
