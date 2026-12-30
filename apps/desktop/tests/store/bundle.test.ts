import { describe, expect, it } from "vitest";
import { buildBundle, healBundle } from "../../electron/store/bundle";
import { defaultSettings } from "../../shared/settings";

describe("bundle", () => {
  it("round-trips the settings through JSON", () => {
    const settings = { ...defaultSettings(), mode: "light" as const, closeToTray: true };
    const json = JSON.stringify(buildBundle(settings, new Date("2026-11-17T10:00:00Z")));
    expect(healBundle(JSON.parse(json))).toEqual({ settings });
  });

  it("refuses another app's file and a newer version", () => {
    const bundle = buildBundle(defaultSettings());
    expect(healBundle({ ...bundle, format: "other" })).toBeNull();
    expect(healBundle({ ...bundle, version: 2 })).toBeNull();
    expect(healBundle(null)).toBeNull();
  });
});
