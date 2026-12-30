import { describe, expect, it } from "vitest";
import { OpError } from "@quest3hud/core/ops/errors";
import {
  MAX_EXPORT_IDS, exportCatalog, exportFolderName, exportIds, freeFolder, type ExportSteps,
} from "../../electron/features/catalogExportCore";

const date = new Date(2026, 2, 7, 23, 59);

describe("export ids", () => {
  it("takes null or safe ids", () => {
    expect(exportIds(null, "#1")).toBeNull();
    expect(exportIds(["a1", "B_2-c"], "#1")).toEqual(["a1", "B_2-c"]);
  });

  it("refuses anything else", () => {
    const many = Array.from({ length: MAX_EXPORT_IDS + 1 }, (_, i) => `s${i}`);
    for (const bad of [undefined, "a1", [], [1], ["../x"], ["/etc"], ["a b"], [""], ["x".repeat(65)], many]) {
      expect(() => exportIds(bad, "#1"), JSON.stringify(bad)?.slice(0, 40)).toThrow(/Invalid argument/);
    }
  });
});

describe("export folder", () => {
  it("is named for the local date", () => {
    expect(exportFolderName(date, 1)).toBe("quest3hud-scans-2026-03-07");
    expect(exportFolderName(date, 2)).toBe("quest3hud-scans-2026-03-07-2");
  });

  it("skips names that are taken", () => {
    const taken = new Set(["/out/quest3hud-scans-2026-03-07", "/out/quest3hud-scans-2026-03-07-2"]);
    expect(freeFolder("/out", date, (path) => taken.has(path))).toBe("/out/quest3hud-scans-2026-03-07-3");
    expect(() => freeFolder("/out", date, () => true)).toThrow(OpError);
  });
});

describe("exportCatalog", () => {
  const steps = (over: Partial<ExportSteps> = {}): ExportSteps => ({
    pickFolder: async () => "/out",
    exists: () => false,
    now: () => date,
    run: async (input) => ({ directory: input.directory, scanCount: input.ids?.length ?? 5, pictureCount: 1 }),
    ...over,
  });

  it("exports into a new subfolder", async () => {
    expect(await exportCatalog(["a"], steps())).toEqual({
      ok: true, output: { directory: "/out/quest3hud-scans-2026-03-07", scanCount: 1, pictureCount: 1 },
    });
    expect(await exportCatalog(null, steps())).toMatchObject({ output: { scanCount: 5 } });
  });

  it("does nothing when the dialog is cancelled", async () => {
    let ran = false;
    const reply = await exportCatalog(null, steps({ pickFolder: async () => null, run: async () => { ran = true; throw new Error(); } }));
    expect(reply).toEqual({ ok: true, output: null });
    expect(ran).toBe(false);
  });

  it("answers failures in the operation error shape", async () => {
    const refused = await exportCatalog(null, steps({ run: async () => { throw new OpError("refused", "No."); } }));
    expect(refused).toEqual({ ok: false, error: { code: "refused", message: "No." } });
    const other = await exportCatalog(null, steps({ run: async () => { throw new Error("EACCES /secret"); } }));
    expect(other).toMatchObject({ ok: false, error: { code: "unavailable", message: "The export failed. See the log." } });
  });
});
