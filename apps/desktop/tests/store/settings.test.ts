import { describe, expect, it } from "vitest";
import { SETTINGS_VERSION, classifySettingsFile, defaultSettings, healSettings, healSettingsPatch, resolveMode } from "../../shared/settings";

describe("defaultSettings", () => {
  it("is dark, with close to tray off", () => {
    expect(defaultSettings()).toEqual({ mode: "dark", closeToTray: false, notifications: true });
  });
});

describe("resolveMode", () => {
  it("system follows the OS; anything else is taken as is", () => {
    expect(resolveMode("system", true)).toBe("dark");
    expect(resolveMode("system", false)).toBe("light");
    expect(resolveMode("light", true)).toBe("light");
  });
});

describe("healSettings", () => {
  it("garbage gives defaults", () => {
    for (const raw of [undefined, null, 4, "x", [], {}]) expect(healSettings(raw)).toEqual(defaultSettings());
  });
  it("reads the stored envelope and bare values", () => {
    const values = { mode: "light", closeToTray: true, notifications: false };
    expect(healSettings({ version: SETTINGS_VERSION, values })).toEqual(values);
    expect(healSettings(values)).toEqual(values);
  });
  it("heals each key on its own and fills the rest", () => {
    expect(healSettings({ version: 1, values: { mode: "system", notifications: "no" } })).toEqual({ ...defaultSettings(), mode: "system" });
  });
  it("a wrong-version envelope gives defaults, a bad version too", () => {
    const values = { mode: "light" };
    expect(healSettings({ version: SETTINGS_VERSION + 1, values })).toEqual(defaultSettings());
    expect(healSettings({ version: "1", values })).toEqual(defaultSettings());
    expect(healSettings({ values })).toEqual(defaultSettings());
  });
});

describe("classifySettingsFile", () => {
  it("tells usable, newer and damaged files apart", () => {
    expect(classifySettingsFile({ version: 1, values: { mode: "light" } })).toBe("ok");
    expect(classifySettingsFile({ mode: "light" })).toBe("ok");
    expect(classifySettingsFile({ version: SETTINGS_VERSION + 1, values: {} })).toBe("newer");
    for (const raw of [null, 4, "x", [], { version: 1 }, { values: {} }, { version: "1", values: {} }, { version: 1, values: 7 }]) {
      expect(classifySettingsFile(raw), JSON.stringify(raw)).toBe("damaged");
    }
  });
});

describe("healSettingsPatch", () => {
  it("keeps valid keys only", () => {
    expect(healSettingsPatch({ mode: "light", nope: 1, closeToTray: true })).toEqual({ mode: "light", closeToTray: true });
    expect(healSettingsPatch({ mode: "auto", closeToTray: 1, notifications: "true" })).toEqual({});
    for (const raw of [undefined, null, 1, "x", []]) expect(healSettingsPatch(raw)).toEqual({});
  });
});
