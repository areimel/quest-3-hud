import { describe, expect, it } from "vitest";
import { pickTarget, toBox, unionBox } from "../../../renderer/screens/profiles/geometry";

const bounds = { x: 0, y: 0, width: 200, height: 100 };

describe("toBox", () => {
  it("puts +y at the top", () => {
    expect(toBox({ x: -50, y: 25, width: 100, height: 50 }, bounds, 2)).toEqual({ left: 0, top: 0, width: 200, height: 100 });
    expect(toBox({ x: 50, y: -25, width: 100, height: 50 }, bounds, 2)).toEqual({ left: 200, top: 100, width: 200, height: 100 });
  });
  it("allows for bounds off the centre", () => {
    expect(toBox({ x: 10, y: -20, width: 20, height: 10 }, { x: 10, y: -20, width: 40, height: 30 }, 1))
      .toEqual({ left: 10, top: 10, width: 20, height: 10 });
  });
});

describe("hit areas", () => {
  const areas = [
    { id: "section", box: { left: 0, top: 0, width: 100, height: 100 } },
    { id: "card", box: { left: 10, top: 10, width: 20, height: 20 } },
  ];
  it("prefers the smallest area under the pointer", () => {
    expect(pickTarget({ x: 15, y: 15 }, areas)).toBe("card");
    expect(pickTarget({ x: 80, y: 80 }, areas)).toBe("section");
    expect(pickTarget({ x: 200, y: 0 }, areas)).toBeNull();
  });
  it("surrounds a group", () => {
    expect(unionBox(areas.map((a) => a.box))).toEqual({ left: 0, top: 0, width: 100, height: 100 });
    expect(unionBox([])).toBeNull();
  });
});
