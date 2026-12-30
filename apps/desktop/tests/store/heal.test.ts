import { describe, expect, it } from "vitest";
import { bool, isoDate, str } from "../../shared/collections/heal";

describe("heal helpers", () => {
  it("str cuts to the limit and drops NUL; bool keeps booleans only", () => {
    expect(str("a\u0000bcd", 2)).toBe("ab");
    expect(str(5, 2, "x")).toBe("x");
    expect(bool("yes", false)).toBe(false);
    expect(bool(true, false)).toBe(true);
  });

  it("isoDate accepts only real calendar dates", () => {
    expect(isoDate("2024-02-29")).toBe("2024-02-29");
    for (const x of ["2025-02-29", "2025-1-1", "2025-13-01", 20250101, null, "2025-01-01T00:00"]) expect(isoDate(x)).toBeNull();
  });
});
