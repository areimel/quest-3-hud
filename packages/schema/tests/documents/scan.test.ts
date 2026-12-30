import { describe, expect, it } from "vitest";
import { emptyScanDescription, scanTitle } from "../../src/documents/scan.ts";

const scan = (name: string, label: string) => ({ label, description: { ...emptyScanDescription(), name } });

describe("scanTitle", () => {
  it("prefers the described name, trimmed and as written", () => {
    expect(scanTitle(scan("  eBook reader ", "book"))).toBe("eBook reader");
  });

  it("falls back to the capitalised label", () => {
    expect(scanTitle(scan("", "laptop"))).toBe("Laptop");
    expect(scanTitle(scan("   ", " cell phone "))).toBe("Cell phone");
  });

  it("says so when there is neither", () => {
    expect(scanTitle(scan("", " "))).toBe("Unknown object");
  });
});
