// Cases of SectionTests.cs, and the widget form rule of HudContractTests.cs.
import { describe, expect, it } from "vitest";
import { sections } from "../../src/contract.ts";
import { eyeAngles, maxScale } from "../../src/layout/comfort.ts";
import { rectEdges, sectionRect, visorBounds, widgetForm, widgetMinSize } from "../../src/layout/sections.ts";

const edges = sections.map((section) => ({ ...section, ...rectEdges(sectionRect(section.id)) }));

/** Degrees by which the worst section corner passes +/-30 yaw or +12/-32 pitch. */
function worstOvershoot(scale: number, radius: number): number {
  return Math.max(
    ...edges.flatMap((s) =>
      [s.left, s.right].flatMap((u) =>
        [s.bottom, s.top].map((v) => {
          const { yaw, pitch } = eyeAngles(u * scale, v * scale, radius);
          return Math.max(Math.abs(yaw) - 30, pitch - 12, -32 - pitch);
        }),
      ),
    ),
  );
}

describe("sections", () => {
  it("states a section as the angles it subtends", () => {
    const rect = sectionRect("TopLeft");
    expect(rect.x).toBeCloseTo(-17.5 * 17.4533);
    expect(rect.y).toBeCloseTo(13 * 17.4533);
    expect(rect.width).toBeCloseTo(14 * 17.4533);
    expect(rect.height).toBeCloseTo(13 * 17.4533);
  });

  it("do not overlap", () => {
    for (const [i, a] of edges.entries()) {
      for (const b of edges.slice(i + 1)) {
        const overlap = a.left < b.right && b.left < a.right && a.bottom < b.top && b.bottom < a.top;
        expect(overlap, `${a.id} overlaps ${b.id}`).toBe(false);
      }
    }
  });

  it.each([
    ["TopLeft", "TopRight"],
    ["Left", "Right"],
    ["BottomLeft", "BottomRight"],
  ] as const)("%s mirrors %s", (leftId, rightId) => {
    const left = sectionRect(leftId);
    expect(left.x).toBeLessThan(0);
    expect(sectionRect(rightId)).toEqual({ ...left, x: -left.x });
  });

  it("puts the middle sections on the centre line", () => {
    for (const id of ["TopCenter", "BottomCenter", "Centre"] as const) expect(sectionRect(id).x).toBe(0);
  });

  it("bounds every section with the margin", () => {
    const bounds = rectEdges(visorBounds(10));
    expect(bounds.left).toBeCloseTo(Math.min(...edges.map((s) => s.left)) - 10);
    expect(bounds.right).toBeCloseTo(Math.max(...edges.map((s) => s.right)) + 10);
    expect(bounds.bottom).toBeCloseTo(Math.min(...edges.map((s) => s.bottom)) - 10);
    expect(bounds.top).toBeCloseTo(Math.max(...edges.map((s) => s.top)) + 10);
  });
});

describe("comfort", () => {
  it.each([0.6, 0.8, 1])("keeps readable sections well inside the zone at radius %s", (radius) => {
    for (const s of edges.filter((section) => !section.overlayOnly)) {
      for (const u of [s.left, s.right]) {
        for (const v of [s.bottom, s.top]) {
          const { yaw, pitch } = eyeAngles(u, v, radius);
          expect(Math.abs(yaw)).toBeLessThanOrEqual(27);
          expect(pitch).toBeGreaterThanOrEqual(-31);
          expect(pitch).toBeLessThanOrEqual(11);
        }
      }
    }
  });

  it.each([0.6, 0.8, 1])("maxScale is the largest comfortable scale at radius %s", (radius) => {
    const max = maxScale(radius);
    expect(max).toBeGreaterThanOrEqual(1);
    expect(max).toBeLessThan(1.6);
    expect(worstOvershoot(max, radius)).toBeLessThanOrEqual(0.001);
    expect(worstOvershoot(max * 1.01, radius)).toBeGreaterThan(0);
  });
});

describe("widget forms", () => {
  it("uses the section's form, else the corner layout in a side section", () => {
    expect(widgetForm("timers", "Left")).toBe("Edge");
    expect(widgetForm("clock", "Left")).toBe("Corner");
    expect(widgetForm("heading", "Left")).toBeNull();
    expect(widgetForm("notes", "TopCenter")).toBeNull();
    expect(widgetForm("hologram", "Left")).toBeNull();
    expect(widgetMinSize("clock", "Left")).toEqual({ width: 150, height: 115 });
    expect(widgetMinSize("Clock", "TopCenter")).toEqual({ width: 225, height: 62 });
  });
});
