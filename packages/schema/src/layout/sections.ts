// The visor sections on the flat plane (SectionLayout in Sections.cs) and which form of a
// widget each one takes (WidgetRegistry.cs). Canvas units, +y up.
import { getSection, layout, sections, widgetFit, widgets } from "../contract.ts";
import type { SectionId, Size, SlotForm, WidgetDefinition } from "../contract.ts";
import { equalsIgnoreCase } from "../text.ts";

/** `FlatRect`: centre and size. */
export interface FlatRect {
  x: number;
  y: number;
  width: number;
  height: number;
}

export interface RectEdges {
  left: number;
  right: number;
  top: number;
  bottom: number;
}

export function rectEdges({ x, y, width, height }: FlatRect): RectEdges {
  return { left: x - width / 2, right: x + width / 2, top: y + height / 2, bottom: y - height / 2 };
}

export function sectionRect(id: SectionId): FlatRect {
  const { yaw, pitch, width, height } = getSection(id);
  const units = layout.unitsPerDegree;
  return {
    x: yaw * units,
    y: (pitch - layout.centreLinePitchDegrees) * units,
    width: width * units,
    height: height * units,
  };
}

/** The smallest rectangle around every section, grown by `margin` on each side. */
export function visorBounds(margin = 0): FlatRect {
  const all = sections.map((section) => rectEdges(sectionRect(section.id)));
  const left = Math.min(...all.map((edges) => edges.left));
  const right = Math.max(...all.map((edges) => edges.right));
  const bottom = Math.min(...all.map((edges) => edges.bottom));
  const top = Math.max(...all.map((edges) => edges.top));
  return {
    x: (left + right) / 2,
    y: (bottom + top) / 2,
    width: right - left + 2 * margin,
    height: top - bottom + 2 * margin,
  };
}

/** As `WidgetRegistry.Find`: ids are matched ignoring case. */
export function findWidget(widgetId: string): WidgetDefinition | undefined {
  return widgets.find((widget) => equalsIgnoreCase(widget.id, widgetId));
}

/** `WidgetDefinition.FormIn`: the layout used in that section, or null if it cannot go there. */
export function widgetForm(widgetId: string, sectionId: SectionId): SlotForm | null {
  const forms = findWidget(widgetId)?.forms;
  if (!forms) return null;
  const { form } = getSection(sectionId);
  if (forms.includes(form)) return form;
  return form === "Edge" && forms.includes(widgetFit.edgeFallsBackTo) ? widgetFit.edgeFallsBackTo : null;
}

/** The least room the widget needs in that section, or null if it cannot go there. */
export function widgetMinSize(widgetId: string, sectionId: SectionId): Size | null {
  const form = widgetForm(widgetId, sectionId);
  return form ? (findWidget(widgetId)?.minSizes[form] ?? null) : null;
}
