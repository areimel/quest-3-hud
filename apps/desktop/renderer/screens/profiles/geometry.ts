// Canvas units (millimetres at 1 m, +y up, rects by centre) to pixels (+y down, by top left).
import type { Rect } from "./types";

export interface Box {
  left: number;
  top: number;
  width: number;
  height: number;
}

export function toBox(rect: Rect, bounds: Rect, scale: number): Box {
  return {
    left: (rect.x - rect.width / 2 - (bounds.x - bounds.width / 2)) * scale,
    top: (bounds.y + bounds.height / 2 - (rect.y + rect.height / 2)) * scale,
    width: rect.width * scale,
    height: rect.height * scale,
  };
}

/** The smallest box around all of them; null for none. */
export function unionBox(boxes: readonly Box[]): Box | null {
  if (boxes.length === 0) return null;
  const left = Math.min(...boxes.map((b) => b.left));
  const top = Math.min(...boxes.map((b) => b.top));
  const right = Math.max(...boxes.map((b) => b.left + b.width));
  const bottom = Math.max(...boxes.map((b) => b.top + b.height));
  return { left, top, width: right - left, height: bottom - top };
}

/** The smallest area under the point, so that a card wins over the section around it. */
export function pickTarget<T>(
  point: { x: number; y: number },
  areas: readonly { id: T; box: Box }[],
): T | null {
  let best: { id: T; size: number } | null = null;
  for (const { id, box } of areas) {
    const inside =
      point.x >= box.left && point.x <= box.left + box.width &&
      point.y >= box.top && point.y <= box.top + box.height;
    const size = box.width * box.height;
    if (inside && (!best || size < best.size)) best = { id, size };
  }
  return best?.id ?? null;
}
