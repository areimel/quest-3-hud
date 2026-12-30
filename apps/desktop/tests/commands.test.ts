import { describe, expect, it } from "vitest";
import { SHELL_COMMANDS, formatKey, goCommands } from "../shared/commands";

describe("commands table", () => {
  it("has unique ids and accelerators", () => {
    const ids = SHELL_COMMANDS.map((c) => c.id);
    expect(new Set(ids).size).toBe(ids.length);
    const accels = SHELL_COMMANDS.flatMap((c) => (c.accelerator ? [c.accelerator] : []));
    expect(new Set(accels).size).toBe(accels.length);
  });
  it("goCommands numbers the first nine screens", () => {
    const go = goCommands(Array.from({ length: 11 }, (_, i) => ({ id: `s${i}`, label: `S${i}` })));
    expect(go).toHaveLength(11);
    expect(go[1]).toMatchObject({ id: "go.s1", label: "Go to S1", accelerator: "CmdOrCtrl+2" });
    expect(go[9].accelerator).toBeUndefined();
  });
  it("formatKey reads right on each platform", () => {
    expect(formatKey("CmdOrCtrl+Shift+L", false)).toBe("Ctrl+Shift+L");
    expect(formatKey("CmdOrCtrl+K", true)).toBe("⌘K");
    expect(formatKey("F11", false)).toBe("F11");
  });
});
