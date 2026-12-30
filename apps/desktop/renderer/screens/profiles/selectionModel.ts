// Where the selection and the keyboard focus belong once a layout edit has moved things.
import { identityOf, widgetAt, type GroupView } from "./groups";
import type { Command, Selection } from "./types";

interface Place { groupId: string; index: number }

const sizeOf = (groups: readonly GroupView[], id: string): number =>
  groups.find((g) => g.id === id)?.widgets.length ?? 0;

/** Where the widget at `place` is after the command; null once it is removed. */
function relocate(command: Command, place: Place, before: readonly GroupView[], after: readonly GroupView[]): Place | null {
  const { groupId, index } = place;
  switch (command.name) {
    case "profiles.reorderWidget": {
      const { input } = command;
      if (input.groupId !== groupId) return place;
      const to = Math.min(Math.max(input.index + input.delta, 0), sizeOf(before, groupId) - 1);
      if (index === input.index) return { groupId, index: to };
      if (index > input.index && index <= to) return { groupId, index: index - 1 };
      if (index < input.index && index >= to) return { groupId, index: index + 1 };
      return place;
    }
    case "profiles.removeWidget":
    case "profiles.moveWidget": {
      const { input } = command;
      if (input.groupId !== groupId || index < input.index) return place;
      if (index > input.index) return { groupId, index: index - 1 };
      if (command.name === "profiles.removeWidget") return null;
      const { toGroupId } = command.input;
      if (toGroupId !== undefined) return { groupId: toGroupId, index: sizeOf(before, toGroupId) };
      const made = after.find((g) => !before.some((old) => old.id === g.id));
      return made ? { groupId: made.id, index: 0 } : null;
    }
    case "profiles.mergeGroups": {
      const { sourceGroupId, targetGroupId } = command.input;
      return groupId === sourceGroupId ? { groupId: targetGroupId, index: sizeOf(before, targetGroupId) + index } : place;
    }
    case "profiles.removeGroup":
      return command.input.groupId === groupId ? null : place;
    default:
      return place;
  }
}

const groupSelection = (groups: readonly GroupView[], groupId: string): Selection | null =>
  groups.some((g) => g.id === groupId) ? { kind: "group", groupId } : null;

export function carrySelection(
  selection: Selection | null,
  command: Command,
  before: readonly GroupView[],
  after: readonly GroupView[],
): Selection | null {
  if (!selection) return null;
  if (selection.kind === "group") {
    const merged = command.name === "profiles.mergeGroups" && command.input.sourceGroupId === selection.groupId;
    return groupSelection(after, merged ? command.input.targetGroupId : selection.groupId);
  }
  const old = widgetAt(before, selection.groupId, selection.index);
  if (!old) return null;
  const place = relocate(command, selection, before, after);
  // A removed widget leaves its group selected, when there still is one.
  if (!place) return command.name === "profiles.removeWidget" ? groupSelection(after, selection.groupId) : null;
  const found = widgetAt(after, place.groupId, place.index);
  return found && identityOf(found) === identityOf(old) ? { kind: "widget", ...place, widget: found.widget } : null;
}

const widgetKeys = (place: Place): string[] => [`menu:${place.groupId}:${place.index}`, `card:${place.groupId}:${place.index}`];

/** The `data-focus` controls that stand for the one just used, best first. */
export function focusKeys(command: Command, before: readonly GroupView[], after: readonly GroupView[]): string[] {
  const anyWidget = (): string[] => {
    const first = after.find((g) => g.widgets.length > 0);
    return first ? widgetKeys({ groupId: first.id, index: 0 }) : [];
  };
  switch (command.name) {
    case "profiles.reorderWidget":
    case "profiles.moveWidget": {
      const place = relocate(command, command.input, before, after);
      return place ? widgetKeys(place) : [];
    }
    case "profiles.removeWidget": {
      const { groupId, index } = command.input;
      const size = sizeOf(after, groupId);
      return size > 0 ? widgetKeys({ groupId, index: Math.min(index, size - 1) }) : anyWidget();
    }
    case "profiles.removeGroup":
      return anyWidget();
    case "profiles.reorderGroup":
      return command.input.delta < 0 ? ["group:earlier", "group:later"] : ["group:later", "group:earlier"];
    case "profiles.moveGroup":
      return ["group-section"];
    case "profiles.mergeGroups":
      return ["group-merge", "group-section"];
    default:
      return [];
  }
}
