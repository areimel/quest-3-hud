// The groups of a profile, read back from the layout so that they always match what is drawn.
import type { Layout, Rect, SectionId, Selection } from "./types";

export type Shown = "placed" | "overflow" | "unsupported";

export interface WidgetView {
  groupId: string;
  index: number;
  widget: string;
  options: Record<string, string>;
  section: SectionId;
  shown: Shown;
  /** Only when placed. */
  rect?: Rect;
}

export interface GroupView {
  id: string;
  section: SectionId;
  widgets: WidgetView[];
}

/** Every group, section by section, each section's groups in their order. */
export function groupsOf(layout: Layout): GroupView[] {
  return layout.sections.flatMap((section) => {
    const groups = new Map<string, GroupView>();
    const lists = [["placed", section.placed], ["overflow", section.overflow], ["unsupported", section.unsupported]] as const;
    for (const [shown, items] of lists) {
      for (const item of items) {
        const group = groups.get(item.groupId) ?? { id: item.groupId, section: section.id, widgets: [] };
        groups.set(group.id, group);
        group.widgets.push({ ...item, section: section.id, shown });
      }
    }
    for (const group of groups.values()) group.widgets.sort((a, b) => a.index - b.index);
    return [...groups.values()];
  });
}

/** The selected widget, or null once something else is at its place. */
export function selectedWidget(groups: readonly GroupView[], selection: Selection | null): WidgetView | null {
  if (selection?.kind !== "widget") return null;
  const found = groups.find((g) => g.id === selection.groupId)?.widgets[selection.index];
  return found?.widget === selection.widget ? found : null;
}

export function selectedGroup(groups: readonly GroupView[], selection: Selection | null): GroupView | null {
  const widget = selectedWidget(groups, selection);
  const id = selection?.kind === "group" ? selection.groupId : widget?.groupId;
  return groups.find((g) => g.id === id) ?? null;
}

export const widgetAt = (groups: readonly GroupView[], groupId: string, index: number): WidgetView | undefined =>
  groups.find((g) => g.id === groupId)?.widgets[index];

/**
 * What tells a widget from its neighbours; the layout gives it no id, so it is the type and the
 * options. `without` leaves out options that are being edited.
 */
export const identityOf = (view: { widget: string; options: Record<string, string> }, without: readonly string[] = []): string =>
  JSON.stringify([view.widget, Object.entries(view.options).filter(([key]) => !without.includes(key)).sort()]);

/** False once a sync has put something else where `view` was. */
export function stillThere(
  groups: readonly GroupView[],
  view: { groupId: string; index: number; widget: string; options: Record<string, string> },
): boolean {
  const found = widgetAt(groups, view.groupId, view.index);
  return found !== undefined && identityOf(found) === identityOf(view);
}
