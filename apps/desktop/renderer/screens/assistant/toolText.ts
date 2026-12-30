// What a tool call is called on screen, and what it acts on.

/** Destructive operations in plain words. Others fall back to the operation's summary. */
const ACTIONS: Record<string, string> = {
  "ai.removeKey": "Delete the stored API key",
  "notes.deleteList": "Delete a whole note list",
  "notes.removeLine": "Remove a line from a list",
  "notes.clearDone": "Remove every ticked line from a list",
  "catalog.delete": "Delete a saved scan and its picture",
  "pair.forget": "Forget the paired headset",
  "profiles.delete": "Delete a profile",
  "profiles.reset": "Reset a profile to how it shipped",
  "profiles.removeWidget": "Remove a widget from a profile",
  "profiles.removeGroup": "Remove a group of widgets from a profile",
};

const trimStop = (text: string): string => text.replace(/\.$/, "");

export const actionText = (name: string, summary: string | undefined): string =>
  ACTIONS[name] ?? (summary ? trimStop(summary) : name);

export const rowText = (name: string, summary: string | undefined): string => (summary ? trimStop(summary) : name);

export interface Named { id: string; name: string; active?: boolean }

export interface Lookups {
  lists?: readonly Named[] | undefined;
  profiles?: readonly Named[] | undefined;
  scans?: readonly { id: string; title: string }[] | undefined;
}

const field = (input: unknown, key: string): string | undefined => {
  const value = (input as Record<string, unknown> | null | undefined)?.[key];
  return typeof value === "string" && value ? value : undefined;
};

/** Operations name a list or profile by id or by name. */
const nameOf = (items: readonly Named[] | undefined, ref: string): string =>
  (items?.find((i) => i.id === ref) ?? items?.find((i) => i.name.toLowerCase() === ref.toLowerCase()))?.name ?? ref;

/** The thing a call acts on, from its input; null when the input names nothing. */
export function targetText(name: string, input: unknown, lookups: Lookups): string | null {
  const [group] = name.split(".");
  const list = field(input, "listId");
  if (list) return nameOf(lookups.lists, list);
  if (group === "profiles") {
    const ref = field(input, "profileId");
    if (ref) return nameOf(lookups.profiles, ref);
    // Left out, it means the active profile.
    if (name === "profiles.reset" || name.startsWith("profiles.remove")) return lookups.profiles?.find((p) => p.active)?.name ?? "the active profile";
  }
  if (group === "catalog") {
    const id = field(input, "id");
    if (id) return lookups.scans?.find((s) => s.id === id)?.title ?? id;
  }
  return field(input, "name") ?? field(input, "provider") ?? null;
}
