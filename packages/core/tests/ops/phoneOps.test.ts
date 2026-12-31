import { phoneOps } from "@quest3hud/schema/contract";
import { describe, expect, it } from "vitest";
import { getOp } from "../../src/ops/registry.ts";

const NOT_ON_PHONE = ["catalog.", "ai.", "chat.", "pair.", "link.", "settings."];

describe("operations the phone offers", () => {
  it("lists only operations that exist", () => {
    for (const id of phoneOps) {
      expect(getOp(id), `phone operation ${id} is not in the registry`).toBeDefined();
    }
  });

  it("lists each operation once", () => {
    const seen = new Set<string>();
    for (const id of phoneOps) {
      expect(seen.has(id), `phone operation ${id} is listed twice`).toBe(false);
      seen.add(id);
    }
  });

  it("leaves out the headset-only areas", () => {
    for (const id of phoneOps) {
      const area = NOT_ON_PHONE.find((prefix) => id.startsWith(prefix));
      expect(area, `phone operation ${id} belongs to a headset-only area`).toBeUndefined();
    }
  });
});
