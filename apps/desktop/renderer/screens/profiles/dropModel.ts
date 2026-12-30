// What a drop means: the operation to run, and whether the target must be asked first.
import { stillThere, type GroupView } from "./groups";
import type { Command, DragSource, DropTarget } from "./types";

/** The subject of `profiles.checkFit` for a drag. */
export const fitSubject = (source: DragSource): { widget: string } | { groupId: string } =>
  source.kind === "group" ? { groupId: source.groupId } : { widget: source.widget };

/** Moves inside a section take no new room, so they are never refused for it. */
export const needsFit = (source: DragSource, target: DropTarget): boolean =>
  source.kind === "palette" || source.section !== target.section;

/** False once a sync has changed what was picked up, so that the drop must not run. */
export function stillHeld(source: DragSource, groups: readonly GroupView[]): boolean {
  if (source.kind === "palette") return true;
  if (source.kind === "widget") return stillThere(groups, source);
  return groups.some((g) => g.id === source.groupId && g.section === source.section);
}

/** Null when the drop changes nothing. */
export function dropCommand(
  profileId: string,
  source: DragSource,
  target: DropTarget,
  groups: readonly GroupView[],
): Command | null {
  if (source.kind === "palette") {
    return { name: "profiles.addWidget", input: { profileId, section: target.section, widget: source.widget } };
  }
  const { groupId } = source;
  if (source.kind === "group") {
    if (source.section !== target.section) {
      return { name: "profiles.moveGroup", input: { profileId, groupId, section: target.section } };
    }
    if (target.kind !== "card" || target.groupId === groupId) return null;
    const peers = groups.filter((g) => g.section === source.section).map((g) => g.id);
    const delta = peers.indexOf(target.groupId) - peers.indexOf(groupId);
    return delta === 0 ? null : { name: "profiles.reorderGroup", input: { profileId, groupId, delta } };
  }
  const { index } = source;
  if (target.kind === "card") {
    if (target.groupId !== groupId) {
      return { name: "profiles.moveWidget", input: { profileId, groupId, index, toGroupId: target.groupId } };
    }
    const delta = target.index - index;
    return delta === 0 ? null : { name: "profiles.reorderWidget", input: { profileId, groupId, index, delta } };
  }
  // Letting go on the section it is already in must not split its group.
  if (target.section === source.section) return null;
  return { name: "profiles.moveWidget", input: { profileId, groupId, index, toSection: target.section } };
}
