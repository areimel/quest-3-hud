import { limits } from "@quest3hud/schema/contract";
import { describe, expect, it } from "vitest";
import { followFields, sliderRange, tidy } from "../../../renderer/screens/profiles/followModel";

describe("follow settings", () => {
  it("offers every numeric setting within the contract's limits", () => {
    expect(followFields.map((f) => f.key).sort()).toEqual(Object.keys(limits.follow).sort());
    expect(sliderRange("scale")).toMatchObject({ min: limits.follow.scale.min, max: limits.follow.scale.max, step: 0.05 });
    expect(sliderRange("deadZoneDegrees").step).toBe(1);
  });
  it("tidies stepped fractions", () => {
    expect(tidy(0.1 + 0.2)).toBe(0.3);
  });
});
