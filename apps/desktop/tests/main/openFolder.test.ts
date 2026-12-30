import { describe, expect, it } from "vitest";
import { openFolder } from "../../electron/openFolder";

describe("openFolder", () => {
  it("resolves when the system opened it", async () => {
    await expect(openFolder(async () => "", "/data")).resolves.toBeUndefined();
  });
  it("rejects with the system's message", async () => {
    await expect(openFolder(async () => "No application found", "/data")).rejects.toThrow("No application found");
  });
});
