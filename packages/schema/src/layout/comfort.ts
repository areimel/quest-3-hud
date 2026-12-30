// `VisorSurface.EyeAngles` and `SectionLayout.MaxScale`: how far the visor can be scaled up.
import { layout, limits, sections } from "../contract.ts";
import { rectEdges, sectionRect } from "./sections.ts";

const DEGREES = 180 / Math.PI;

/** Where a flat point appears from the eye: yaw from the centre line, pitch from the horizon. */
export function eyeAngles(u: number, v: number, radius: number): { yaw: number; pitch: number } {
  // VisorSurface.Bend at depth 0, then seen from the eye at (0, 0, -1).
  const a = u / layout.unitsPerMetre / radius;
  const b = v / layout.unitsPerMetre / radius;
  const x = radius * Math.sin(a) * Math.cos(b);
  const y = radius * Math.sin(b);
  const z = radius * Math.cos(a) * Math.cos(b) - radius + 1;
  return {
    yaw: Math.atan2(x, z) * DEGREES,
    pitch: Math.atan2(y, Math.hypot(x, z)) * DEGREES + layout.centreLinePitchDegrees,
  };
}

function isComfortable(scale: number, radius: number): boolean {
  const { maxYawDegrees, minPitchDegrees, maxPitchDegrees } = layout.comfort;
  return sections.every((section) => {
    const { left, right, top, bottom } = rectEdges(sectionRect(section.id));
    return [left, right].every((u) =>
      [bottom, top].every((v) => {
        const { yaw, pitch } = eyeAngles(u * scale, v * scale, radius);
        return Math.abs(yaw) <= maxYawDegrees && pitch >= minPitchDegrees && pitch <= maxPitchDegrees;
      }),
    );
  });
}

/** The largest size multiplier that keeps every section corner within the comfort limits. */
export function maxScale(radius: number): number {
  let low = 0;
  let high = limits.follow.scale.max;
  if (isComfortable(high, radius)) return high;
  for (let i = 0; i < layout.comfort.maxScaleSearchSteps; i++) {
    const middle = (low + high) / 2;
    if (isComfortable(middle, radius)) low = middle;
    else high = middle;
  }
  return low;
}
