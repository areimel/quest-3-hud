// Setting a widget's option, with the check the layout rules cannot make: that a notes list
// option names a list that exists.
import type { Profile } from "@quest3hud/schema/documents/profile";
import { setWidgetOption } from "@quest3hud/schema/layout/editor";
import type { EditResult } from "@quest3hud/schema/layout/editor";
import { findWidget } from "@quest3hud/schema/layout/sections";
import { equalsIgnoreCase } from "@quest3hud/schema/text";
import type { DocumentStore } from "../context.ts";
import { findByName, readLists } from "../notes/book.ts";

export interface OptionEdit {
  groupId: string;
  index: number;
  key: string;
  /** "" removes the option. */
  value: string;
}

export async function setOption(
  store: DocumentStore,
  profile: Profile,
  edit: OptionEdit,
): Promise<EditResult> {
  const placement = profile.groups.find((group) => group.id === edit.groupId)?.widgets[edit.index];
  const option = placement && findWidget(placement.widget)?.options[edit.key];
  if (option?.type !== "noteListName" || edit.value === "") return setWidgetOption(profile, edit);

  // By name, then by id, as the headset resolves it.
  const lists = await readLists(store);
  const list =
    findByName(lists, edit.value) ?? lists.find((item) => equalsIgnoreCase(item.id, edit.value));
  if (!list) return { ok: false, reason: `There is no notes list called "${edit.value}".` };
  return setWidgetOption(profile, { ...edit, value: list.name });
}
