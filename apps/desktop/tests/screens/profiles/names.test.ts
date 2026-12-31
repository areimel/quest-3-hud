import { WIDGET_IDS } from "@quest3hud/schema/contract";
import { describe, expect, it } from "vitest";
import { widgetDescription, widgetIcon } from "../../../renderer/screens/profiles/names";

describe("widget names", () => {
  it("describes every widget the contract lists", () => {
    for (const id of WIDGET_IDS) {
      expect(widgetDescription(id), `widget ${id} has no description`).not.toBe("");
    }
  });

  it("gives every widget its own icon, not the fallback", () => {
    const fallback = widgetIcon("nothing-like-this");
    for (const id of WIDGET_IDS) {
      expect(widgetIcon(id), `widget ${id} has the fallback icon`).not.toBe(fallback);
    }
  });
});
