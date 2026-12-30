// The port of ProfileEditor.cs. Every operation returns a new profile or the headset's
// refusal sentence; the input is never changed.
import { editorReasons, getSection, limits } from "../contract.ts";
import type { PlaceableSectionId, SectionId, Size, WidgetOption } from "../contract.ts";
import { freeGroupId } from "../documents/profile.ts";
import type { Profile, WidgetGroup, WidgetPlacement } from "../documents/profile.ts";
import { joined } from "../text.ts";
import { arrange } from "./flow.ts";
import { findWidget, widgetMinSize } from "./sections.ts";

export type Refusal = { ok: false; reason: string };
export type EditResult = { ok: true; profile: Profile } | Refusal;
export type FitResult = { ok: true } | Refusal;

// Refusals of `setWidgetOption`, which the headset has no editor operation for.
export const OPTION_NOT_SETTABLE = "That option cannot be set.";
export const OPTION_VALUE_NOT_ALLOWED = "That value is not allowed.";

const refused = (reason: string): Refusal => ({ ok: false, reason });

const findGroup = (profile: Profile, groupId: string) =>
  profile.groups.find((group) => group.id === groupId);

const hasWidget = (group: WidgetGroup, index: number) =>
  Number.isInteger(index) && index >= 0 && index < group.widgets.length;

/**
 * Why `incoming` cannot join what the section holds, or null. Residents with no form there
 * are not shown, so they take no room.
 */
function holdRefusal(
  profile: Profile,
  target: SectionId,
  incoming: readonly WidgetPlacement[],
): string | null {
  if (getSection(target).overlayOnly) return editorReasons.KeptClear;

  const sizes: Size[] = [];
  for (const group of profile.groups) {
    if (group.section !== target) continue;
    for (const widget of group.widgets) {
      const size = incoming.includes(widget) ? null : widgetMinSize(widget.widget, target);
      if (size) sizes.push(size);
    }
  }
  for (const widget of incoming) {
    const size = widgetMinSize(widget.widget, target);
    if (!size) return editorReasons.CannotGoThere;
    sizes.push(size);
  }
  return arrange(target, sizes) ? null : editorReasons.NoRoom;
}

/**
 * Runs a change on a copy. `change` returns a refusal sentence, or nothing once made. A
 * result too large for the wire format (only possible with unknown widgets, which take no
 * room) is refused too, as cleaning would silently drop the excess.
 */
function edit(profile: Profile, change: (copy: Profile) => string | null | void): EditResult {
  const copy = structuredClone(profile);
  const reason = change(copy);
  if (reason) return refused(reason);
  const tooLarge =
    copy.groups.length > limits.profileMaxGroups ||
    copy.groups.some((group) => group.widgets.length > limits.groupMaxWidgets);
  return tooLarge ? refused(editorReasons.NoRoom) : { ok: true, profile: copy };
}

function newGroup(profile: Profile, section: PlaceableSectionId, widget: WidgetPlacement): WidgetGroup {
  const all = [...profile.groups, ...(profile.unplaced ?? [])];
  const id = freeGroupId(section, new Set(all.map((group) => group.id)));
  return { id, section, widgets: [widget] };
}

const removeFrom = <T>(list: T[], item: T) => list.splice(list.indexOf(item), 1);

/** Removes a widget, and its group once that is empty. */
function takeOut(profile: Profile, group: WidgetGroup, index: number): void {
  group.widgets.splice(index, 1);
  if (group.widgets.length === 0) removeFrom(profile.groups, group);
}

/** Moves an item, stopping at the ends. False if it would not move at all. */
function shift<T>(list: T[], index: number, delta: number): boolean {
  const to = Math.min(Math.max(index + delta, 0), list.length - 1);
  if (!Number.isInteger(delta) || index < 0 || to === index) return false;
  list.splice(to, 0, ...list.splice(index, 1));
  return true;
}

/** Moves a whole group to the end of another section. */
export function moveGroup(profile: Profile, args: { groupId: string; target: SectionId }): EditResult {
  return edit(profile, (copy) => {
    const group = findGroup(copy, args.groupId);
    if (!group) return editorReasons.NoSuchGroup;
    if (group.section === args.target) return editorReasons.AlreadyThere;
    const reason = holdRefusal(copy, args.target, group.widgets);
    if (reason) return reason;

    removeFrom(copy.groups, group);
    group.section = args.target as PlaceableSectionId;
    copy.groups.push(group);
  });
}

/** Moves one widget to the end of another group. */
export function moveWidget(
  profile: Profile,
  args: { groupId: string; index: number; targetGroupId: string },
): EditResult {
  return edit(profile, (copy) => {
    const source = findGroup(copy, args.groupId);
    const target = findGroup(copy, args.targetGroupId);
    if (!source || !target) return editorReasons.NoSuchGroup;
    if (!hasWidget(source, args.index)) return editorReasons.NoSuchWidget;
    if (source === target) return editorReasons.AlreadyThere;
    const widget = source.widgets[args.index]!;
    const reason = holdRefusal(copy, target.section, [widget]);
    if (reason) return reason;

    target.widgets.push(widget);
    takeOut(copy, source, args.index);
  });
}

/** Moves one widget into a new group of its own in `target`. */
export function moveWidgetToSection(
  profile: Profile,
  args: { groupId: string; index: number; target: SectionId },
): EditResult {
  return edit(profile, (copy) => {
    const source = findGroup(copy, args.groupId);
    if (!source) return editorReasons.NoSuchGroup;
    if (!hasWidget(source, args.index)) return editorReasons.NoSuchWidget;
    if (source.widgets.length === 1 && source.section === args.target) return editorReasons.AlreadyThere;
    const widget = source.widgets[args.index]!;
    const reason = holdRefusal(copy, args.target, [widget]);
    if (reason) return reason;

    const group = newGroup(copy, args.target as PlaceableSectionId, widget);
    takeOut(copy, source, args.index);
    copy.groups.push(group);
  });
}

/** Moves a group `delta` places among the groups of its section. */
export function reorder(profile: Profile, args: { groupId: string; delta: number }): EditResult {
  return edit(profile, (copy) => {
    const group = findGroup(copy, args.groupId);
    if (!group) return editorReasons.NoSuchGroup;
    const peers = copy.groups.filter((other) => other.section === group.section);
    const places = peers.map((peer) => copy.groups.indexOf(peer));
    if (!shift(peers, peers.indexOf(group), args.delta)) return editorReasons.CannotMoveFurther;
    places.forEach((place, i) => (copy.groups[place] = peers[i]!));
  });
}

/** Moves a widget `delta` places within its group. */
export function reorderWidget(
  profile: Profile,
  args: { groupId: string; index: number; delta: number },
): EditResult {
  return edit(profile, (copy) => {
    const group = findGroup(copy, args.groupId);
    if (!group) return editorReasons.NoSuchGroup;
    if (!hasWidget(group, args.index)) return editorReasons.NoSuchWidget;
    if (!shift(group.widgets, args.index, args.delta)) return editorReasons.CannotMoveFurther;
  });
}

/** Adds a widget to the last group of a section, creating one if it is empty. */
export function addWidget(profile: Profile, args: { section: SectionId; widgetId: string }): EditResult {
  return edit(profile, (copy) => {
    if (!args.widgetId) return editorReasons.CannotGoThere;
    const widget: WidgetPlacement = { widget: args.widgetId, options: {} };
    const reason = holdRefusal(copy, args.section, [widget]);
    if (reason) return reason;

    const last = copy.groups.findLast((group) => group.section === args.section);
    if (last) last.widgets.push(widget);
    else copy.groups.push(newGroup(copy, args.section as PlaceableSectionId, widget));
  });
}

export function removeWidget(profile: Profile, args: { groupId: string; index: number }): EditResult {
  return edit(profile, (copy) => {
    const group = findGroup(copy, args.groupId);
    if (!group) return editorReasons.NoSuchGroup;
    if (!hasWidget(group, args.index)) return editorReasons.NoSuchWidget;
    takeOut(copy, group, args.index);
  });
}

export function removeGroup(profile: Profile, args: { groupId: string }): EditResult {
  return edit(profile, (copy) => {
    const group = findGroup(copy, args.groupId);
    if (!group) return editorReasons.NoSuchGroup;
    removeFrom(copy.groups, group);
  });
}

/** Appends every widget of the source group to the target group and removes the source. */
export function mergeGroups(
  profile: Profile,
  args: { sourceGroupId: string; targetGroupId: string },
): EditResult {
  return edit(profile, (copy) => {
    const source = findGroup(copy, args.sourceGroupId);
    const target = findGroup(copy, args.targetGroupId);
    if (!source || !target) return editorReasons.NoSuchGroup;
    if (source === target) return editorReasons.AlreadyThere;
    const reason = holdRefusal(copy, target.section, source.widgets);
    if (reason) return reason;

    target.widgets.push(...source.widgets);
    removeFrom(copy.groups, source);
  });
}

const fitResult = (reason: string | null): FitResult => (reason ? refused(reason) : { ok: true });

/** Whether `addWidget` of this widget to the section would find room. */
export function canHold(profile: Profile, section: SectionId, widgetId: string): FitResult {
  return fitResult(holdRefusal(profile, section, [{ widget: widgetId, options: {} }]));
}

/** Whether the section has room for this group; true of a group already in it if it all fits. */
export function canHoldGroup(profile: Profile, section: SectionId, groupId: string): FitResult {
  const group = findGroup(profile, groupId);
  if (!group) return refused(editorReasons.NoSuchGroup);
  return fitResult(holdRefusal(profile, section, group.widgets));
}

/** The value to store, "" to remove the option, or null if it is not allowed. */
function optionValue(option: WidgetOption, value: string): string | null {
  if (value === "") return "";
  if (option.type === "enum") return option.values?.includes(value) ? value : null;
  if (option.type === "enumList") {
    const ids = value.split(",");
    const allowed = ids.every((id) => option.values?.includes(id));
    return allowed && new Set(ids).size === ids.length ? value : null;
  }
  if (option.type === "noteListName") return joined(value, limits.notes.maxNameLength) === value ? value : null;
  return null;
}

/** Sets a synced option of one placed widget; an empty value removes it. */
export function setWidgetOption(
  profile: Profile,
  args: { groupId: string; index: number; key: string; value: string },
): EditResult {
  return edit(profile, (copy) => {
    const group = findGroup(copy, args.groupId);
    if (!group) return editorReasons.NoSuchGroup;
    if (!hasWidget(group, args.index)) return editorReasons.NoSuchWidget;
    const placement = group.widgets[args.index]!;
    const options = findWidget(placement.widget)?.options ?? {};
    const option = Object.hasOwn(options, args.key) ? options[args.key] : undefined;
    if (!option?.synced) return OPTION_NOT_SETTABLE;
    const value = optionValue(option, args.value);
    if (value === null) return OPTION_VALUE_NOT_ALLOWED;
    if (value === "") delete placement.options[args.key];
    else placement.options[args.key] = value;
  });
}
