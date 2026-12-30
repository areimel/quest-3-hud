import { describe, expect, it, vi } from "vitest";
import { MAX_SCREENS, buildTemplate, sanitizeScreens } from "../../electron/menuTemplate";

describe("sanitizeScreens", () => {
  it("throws for anything but a list", () => {
    for (const raw of [undefined, null, 1, "x", {}]) expect(() => sanitizeScreens(raw)).toThrow("Invalid argument");
  });
  it("drops bad items and unknown keys, and caps the count", () => {
    expect(sanitizeScreens([{ id: "notes", label: "Notes", x: 1 }, { id: "Bad Id", label: "a" }, { id: "a", label: "a\nb" }, 4]))
      .toEqual([{ id: "notes", label: "Notes" }]);
    expect(sanitizeScreens(Array.from({ length: 40 }, (_, i) => ({ id: `s${i}`, label: "S" })))).toHaveLength(MAX_SCREENS);
  });
});

describe("buildTemplate", () => {
  const env = (mac: boolean) => ({ mac, dev: false, screens: [{ id: "notes", label: "Notes" }], send: vi.fn(), openLink: vi.fn() });

  it("sends the command id when an entry is clicked", () => {
    const e = env(false);
    const go = buildTemplate(e).find((m) => m.label === "Go")!;
    const item = (go.submenu as { label: string; click(): void; accelerator: string }[])[0];
    expect(item.accelerator).toBe("CmdOrCtrl+1");
    item.click();
    expect(e.send).toHaveBeenCalledWith("go.notes");
  });
  it("uses Mac roles for the Mac groups", () => {
    expect(buildTemplate(env(true)).map((m) => m.role)).toEqual(expect.arrayContaining(["appMenu", "editMenu", "windowMenu"]));
  });
});
