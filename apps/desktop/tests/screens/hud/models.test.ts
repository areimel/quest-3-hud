import { describe, expect, it } from "vitest";
import { defaultPrefs } from "@quest3hud/schema/documents/prefs";
import { levelFields, sliderFields, toggleFields } from "../../../renderer/screens/hud/prefsModel";
import { emptySearch, formatCoordinates, searchReducer, searchStatus, waiting } from "../../../renderer/screens/hud/searchModel";

describe("prefs fields", () => {
  it("covers every preference but the active profile", () => {
    const { activeProfileId, visor, ...rest } = defaultPrefs();
    const keys = [...toggleFields, ...levelFields, ...sliderFields].map((field) => field.key);
    expect(keys.sort()).toEqual([...Object.keys(rest), ...Object.keys(visor)].sort());
  });
  it("reads and words each slider", () => {
    const [brightness, curve] = sliderFields;
    expect(brightness!.format(brightness!.read(defaultPrefs()))).toBe("100%");
    expect(curve!.format(curve!.read(defaultPrefs()))).toBe("Medium, 0.80 m");
    expect(curve!.format(0.6)).toBe("Tight, 0.60 m");
    expect(curve!.format(1)).toBe("Gentle, 1.00 m");
  });
});

describe("place search", () => {
  const typed = searchReducer(emptySearch, { type: "type", text: " Oslo " });
  const sent = searchReducer(typed, { type: "settle" });

  it("sends the trimmed text once typing pauses", () => {
    expect(waiting(typed)).toBe(true);
    expect(sent.query).toBe("Oslo");
    expect(waiting(sent)).toBe(false);
  });
  it("forgets the query when the box is emptied", () => {
    expect(searchReducer(sent, { type: "type", text: "  " }).query).toBeNull();
    expect(searchReducer(sent, { type: "clear" })).toEqual(emptySearch);
  });
  it("names its state", () => {
    expect(searchStatus(emptySearch, { failed: false })).toBe("idle");
    expect(searchStatus(typed, { failed: false })).toBe("pending");
    expect(searchStatus(sent, { failed: false })).toBe("pending");
    expect(searchStatus(sent, { places: [], failed: false })).toBe("none");
    expect(searchStatus(sent, { places: [1], failed: false })).toBe("results");
    expect(searchStatus(sent, { failed: true })).toBe("failed");
    expect(searchStatus(searchReducer(sent, { type: "type", text: "Oslob" }), { places: [1], failed: false })).toBe("pending");
  });
  it("words coordinates", () => {
    expect(formatCoordinates(-33.868, 151.2093)).toBe("33.87° S, 151.21° E");
  });
});
