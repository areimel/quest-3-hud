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
