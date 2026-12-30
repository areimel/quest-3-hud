// Cases of SectionTests.cs for SectionFlow, and the shipped profiles.
import { readdirSync, readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { sections } from "../../src/contract.ts";
import { cleanProfile, defaultFollow } from "../../src/documents/profile.ts";
import type { Profile, WidgetGroup, WidgetPlacement } from "../../src/documents/profile.ts";
import { arrange, arrangeSection } from "../../src/layout/flow.ts";
import { rectEdges, sectionRect } from "../../src/layout/sections.ts";

const min = (width: number, height: number) => ({ width, height });

describe("arrange", () => {
  it("returns nothing for nothing and fills the section with a lone item", () => {
    expect(arrange("Left", [])).toEqual([]);
    expect(arrange("TopLeft", [min(50, 30)])).toEqual([sectionRect("TopLeft")]);
  });

  it("stacks down from the top", () => {
    const area = sectionRect("TopLeft");
    const [a, b] = arrange("TopLeft", [min(50, 40), min(60, 30)])!;
    expect(rectEdges(a!).top).toBeCloseTo(rectEdges(area).top);
    expect(rectEdges(b!).top).toBeCloseTo(rectEdges(a!).bottom - 6);
    expect([a!.height, b!.height, b!.width]).toEqual([40, 30, area.width]);
  });

  it("stacks upward in a bottom section", () => {
    const [a, b] = arrange("BottomLeft", [min(50, 40), min(50, 30)])!;
    expect(rectEdges(a!).bottom).toBeCloseTo(rectEdges(sectionRect("BottomLeft")).bottom);
    expect(rectEdges(b!).bottom).toBeCloseTo(rectEdges(a!).top + 6);
  });

  it("shares spare width equally in a row", () => {
    const area = sectionRect("TopCenter");
    const [a, b] = arrange("TopCenter", [min(60, 30), min(100, 30)])!;
    expect(rectEdges(a!).left).toBeCloseTo(rectEdges(area).left);
    expect(rectEdges(b!).right).toBeCloseTo(rectEdges(area).right);
    expect(rectEdges(b!).left).toBeCloseTo(rectEdges(a!).right + 6);
    expect(b!.width - a!.width).toBeCloseTo(40);
    expect(a!.height).toBe(area.height);
  });

  it("refuses overflow", () => {
    const { width, height } = sectionRect("TopLeft");
    expect(arrange("TopLeft", [min(width + 1, 10)])).toBeNull();
    expect(arrange("TopLeft", [min(10, height + 1)])).toBeNull();
    // Each fits alone, and both would without the gap between them.
    expect(arrange("TopLeft", [min(10, height / 2), min(10, height / 2)])).toBeNull();
    expect(arrange("TopLeft", [min(width, height + 0.005)])).not.toBeNull();
  });
});

const put = (id: string, section: WidgetGroup["section"], ...ids: string[]): WidgetGroup => ({
  id,
  section,
  widgets: ids.map((widget): WidgetPlacement => ({ widget, options: {} })),
});

describe("arrangeSection", () => {
  it("skips what cannot be shown and leaves out the last that do not fit", () => {
    const result = arrangeSection("TopLeft", [
      put("a", "TopLeft", "hologram", "clock", "heading", "battery", "notes"),
      put("b", "TopRight", "weather"),
    ]);
    expect(result.fits).toBe(false);
    expect(result.placed.map((w) => [w.placement.widget, w.index, w.form])).toEqual([
      ["clock", 1, "Corner"],
      ["battery", 3, "Corner"],
    ]);
    expect(result.overflow.map((w) => w.placement.widget)).toEqual(["notes"]);
    expect(result.unsupported.map((w) => w.placement.widget)).toEqual(["hologram", "heading"]);
  });
});

const folder = new URL("../../../../apps/vr/Assets/Hud/Resources/hud/profiles/", import.meta.url);

function shipped(file: string): Profile {
  const raw = JSON.parse(readFileSync(new URL(file, folder), "utf8"));
  return cleanProfile({
    ...raw,
    follow: { ...defaultFollow(), ...raw.follow },
    groups: raw.groups.map((group: WidgetGroup) => ({
      ...group,
      widgets: group.widgets.map((widget) => ({ ...widget, options: widget.options ?? {} })),
    })),
  });
}

const files = readdirSync(folder).filter((name) => name.endsWith(".json"));

describe("shipped profiles", () => {
  it("are all read", () => expect(files.length).toBe(3));

  it.each(files)("%s arranges with everything fitting", (file) => {
    const profile = shipped(file);
    expect(profile.unplaced).toBeUndefined();
    let placed = 0;
    for (const section of sections) {
      const result = arrangeSection(section.id, profile.groups);
      expect(result.fits, section.id).toBe(true);
      expect(result.unsupported, section.id).toEqual([]);
      placed += result.placed.length;
    }
    expect(placed).toBe(profile.groups.flatMap((group) => group.widgets).length);
  });
});
