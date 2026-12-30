import { describe, expect, it } from "vitest";
import { qrPath } from "../renderer/lib/qrPath";

describe("qrPath", () => {
  it("draws one rectangle per run of dark modules, inside the quiet zone", () => {
    const rows = ["##.", "..#", "..."];
    expect(qrPath(3, (r, c) => rows[r]?.[c] === "#")).toBe("M4 4h2v1h-2zM6 5h1v1h-1z");
  });
});
