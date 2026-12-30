// `SectionFlow.Arrange`, and what `WidgetHost` shows of a section.
import { getSection, layout } from "../contract.ts";
import type { SectionId, Size, SlotForm } from "../contract.ts";
import type { WidgetGroup, WidgetPlacement } from "../documents/profile.ts";
import { rectEdges, sectionRect, widgetForm, widgetMinSize } from "./sections.ts";
import type { FlatRect } from "./sections.ts";

/**
 * One rectangle per minimum size, in the same order, or null when they do not fit; content
 * is never shrunk.
 */
export function arrange(sectionId: SectionId, minSizes: readonly Size[]): FlatRect[] | null {
  const count = minSizes.length;
  if (count === 0) return [];

  const area = sectionRect(sectionId);
  const vertical = getSection(sectionId).flow === "Vertical";
  const { flowGap: gap, flowTolerance: tolerance } = layout;
  let used = gap * (count - 1);
  for (const { width, height } of minSizes) {
    if (width > area.width + tolerance || height > area.height + tolerance) return null;
    used += vertical ? height : width;
  }
  const spare = (vertical ? area.height : area.width) - used;
  if (spare < -tolerance) return null;
  if (count === 1) return [area];

  const upward = layout.upwardSections.includes(sectionId);
  const share = Math.max(0, spare) / count;
  const { left, top, bottom } = rectEdges(area);
  let offset = 0;
  return minSizes.map((min) => {
    if (vertical) {
      const { height } = min;
      const y = upward ? bottom + offset + height / 2 : top - offset - height / 2;
      offset += height + gap;
      return { x: area.x, y, width: area.width, height };
    }
    const width = min.width + share;
    const x = left + offset + width / 2;
    offset += width + gap;
    return { x, y: area.y, width, height: area.height };
  });
}

/** Where a widget sits in a profile. */
export interface WidgetRef {
  groupId: string;
  index: number;
  placement: WidgetPlacement;
}

export interface PlacedWidget extends WidgetRef {
  form: SlotForm;
  rect: FlatRect;
}

export interface SectionArrangement {
  /** False when the headset would leave something out for lack of room. */
  fits: boolean;
  placed: PlacedWidget[];
  /** Left out for lack of room: the last ones, as on the headset. */
  overflow: WidgetRef[];
  /** Unknown widgets and ones with no form for this section: never shown, take no room. */
  unsupported: WidgetRef[];
}

/** What the headset shows in a section, given the groups of a profile (others are ignored). */
export function arrangeSection(sectionId: SectionId, groups: readonly WidgetGroup[]): SectionArrangement {
  const shown: { ref: WidgetRef; form: SlotForm; size: Size }[] = [];
  const unsupported: WidgetRef[] = [];
  for (const group of groups) {
    if (group.section !== sectionId) continue;
    group.widgets.forEach((placement, index) => {
      const ref = { groupId: group.id, index, placement };
      const form = widgetForm(placement.widget, sectionId);
      const size = widgetMinSize(placement.widget, sectionId);
      if (form && size) shown.push({ ref, form, size });
      else unsupported.push(ref);
    });
  }

  const sizes = shown.map((item) => item.size);
  let rects = arrange(sectionId, sizes);
  while (rects === null) {
    sizes.pop();
    rects = arrange(sectionId, sizes);
  }
  const placed = rects.map((rect, i) => ({ ...shown[i]!.ref, form: shown[i]!.form, rect }));
  const overflow = shown.slice(rects.length).map((item) => item.ref);
  return { fits: overflow.length === 0, placed, overflow, unsupported };
}
